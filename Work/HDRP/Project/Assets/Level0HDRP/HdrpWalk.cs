using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

// Two copies of a blind passage are built 36 metres apart. The matching planes
// are half-open so that a stationary player on the join cannot bounce between them.
[Serializable]
public struct FoldPath
{
    [SerializeField] int northPasses;
    [SerializeField] bool counted, detour;
    public bool InSpur => detour;
    public int Passes => northPasses;
    public bool VisitCenter => counted;
    public static FoldPath Doorway() => new FoldPath{counted=true,detour=true};

    public float Traverse(float x,float z)
    {
        // Only the central hall closes a junction. A player who walked
        // away can reopen it on the next pass, without repeating both laps.
        if(Mathf.Abs(z)<4f){
            if(detour)northPasses=2;
            counted=false;detour=false;
        }
        if(Mathf.Abs(z-18f)<1.20f)
        {
            // Crossing the left edge of the gallery is not a reset.
            if(x<0f || detour)return 0;
            if(!counted)
            {
                counted=true;
                if(++northPasses==3){northPasses=0;detour=true;return 0;}
            }
            return -36f;
        }
        if(Mathf.Abs(z+18f)<1.20f && x<0f)
        {
            // Backtracking uses the inverse mapping, never another roll.
            counted=true;return 36f;
        }
        return 0;
    }
}

// Reaching the junction alone is safe. Commit only with the capsule fully
// across the door. The clock belongs to the player, never to the F or V toggle.
public struct RedRoomClock
{
    public const float FullCd=810f, FullRange=20f;
    public bool Inside { get; private set; }
    public float Seconds { get; private set; }
    int reserve, visited;
    public int Ending {get; private set;}
    public float EndAt => 75+Math.Max(0,reserve-visited);
    public float OutAt => 48+(EndAt-75)*.8f;
    public float BlackAt => EndAt-9-Ending;
    public bool Blind => Inside && Seconds>=BlackAt;
    public bool Dead => Inside && Seconds>=EndAt;
    public float Power => 1-Ease(9,OutAt);
    public float Candela => FullCd*Power;
    public float Reach => 1f+(FullRange-1f)*Power;
    // Leave the space readable while the player explores. The last few
    // seconds of sight belong to the room lights, not the flashlight.
    public float Darkness => .28f*Ease(16,OutAt)+.72f*Ease(OutAt,BlackAt);
    public float Voices => !Inside || Blind ? 0f : Ease(9,BlackAt-4);
    public float Chorus => !Inside || Blind ? 0f : Ease(23,BlackAt-2);
    float Ease(float lo,float hi)
    {
        float q=Math.Max(0f,Math.Min(1f,(Seconds-lo)/(hi-lo)));
        return q*q*(3f-2f*q);
    }
    public bool Enter(bool branch,float x,float z)
    {
        if(Inside || !branch || x<= -4.8f || x>=9.6f || z<21.75f || z>30)return false;
        Inside=true;SetDread(100,0);return true;
    }
    public void SetDread(double points,int salt){
        if(!Inside||Seconds>0)return;
        reserve=(int)(Math.Max(0,Math.Min(100,points))*.1)+(int)((uint)salt%6);
        Ending=(int)((uint)salt%3);
    }
    // Each discovery advances the sequence once, never extends it or
    // bypasses the last stages. Endpoints freeze before light loss.
    public void Discover(bool loop,bool deep){
        if(!Inside||Seconds>=45)return;
        if(loop)visited|=1;
        if(deep)visited|=2;
    }
    public void Tick(float seconds,bool paused)
    {
        if(Inside && !paused && !Dead && seconds>0)
            Seconds=Math.Min(EndAt,Seconds+seconds);
    }
}

// The left-hand return run contains two identical 4.8 m bays. Fold only
// northbound and at most twice. Looking around or backing up is safe.
public struct RedPassage {
    public int Turns { get; private set; }
    public bool Deep { get; private set; }
    public bool Exposed { get; private set; }
    public bool Shortcut { get; private set; }
    public float Advance(float x,float oldZ,float z,float t){
        if(z>=11.6f)Deep=true;
        if(z>13.85f&&x>4.8f&&x<9.4f)Exposed=true;
        if(t>=36||Deep||Turns>0)Shortcut=true;
        if(x>=-2.52f||oldZ>=9.6f||z<9.6f||Turns>=2||t>=55)return 0;
        if(Turns==0||t>=24){
            Turns++;Shortcut=true;
            return -4.8f;
        }
        return 0;
    }
}

// Single-player only. Store point-seconds so location switches never discard
// fractions. Only this clock spends SAN; a sealed bottle credits a fixed amount.
public struct Sanity
{
    public enum Zone { Hall, Damp, Unlit, Passage, Red, Depot }
    const double Capacity=6000.0;
    double spent;
    public Zone Current { get; private set; }
    public bool Lost => spent>=Capacity;
    public double Points => (Capacity-spent)/60.0;
    public static int PerMinute(Zone area)
    {
        switch(area)
        {
            case Zone.Depot:return 1;
            case Zone.Damp:return 4;
            case Zone.Unlit:return 8;
            case Zone.Passage:return 12;
            case Zone.Red:return 80;
            default:return 2;
        }
    }
    public void SetPoints(double value){spent=Capacity-Math.Max(0,Math.Min(100,value))*60;}
    public static bool WetCarpet(float x,float z) =>
        (x>=6 && x<12 && z>=3 && z<9) || (x>=-6 && x< -3 && z>=-3 && z<0);
    public static Zone Region(float x,float z,bool dark,bool red)
    {
        if(red)return Zone.Red;
        if(Math.Abs(z)>15f)return Zone.Passage;
        if(dark)return Zone.Unlit;
        return WetCarpet(x,z)?Zone.Damp:Zone.Hall;
    }
    public void Tick(Zone area,double seconds,bool paused)
    {
        if(paused || Lost)return;
        Current=area;
        if(seconds>0)
        {
            spent=Math.Min(Capacity,spent+seconds*PerMinute(Current));
            if(Capacity-spent<1e-7)spent=Capacity;
        }
    }
}

// Local, two-step console. No preferences, save file, or persistent command history.
public struct CommandGate
{
    public bool Unlocked { get; private set; }
    public bool Waiting { get; private set; }
    public void Cancel(){Waiting=false;}
    public bool Submit(string line)
    {
        if(Unlocked)return true;
        if(!Waiting)
        {
            Waiting=string.Equals(line,"/xuchicken",StringComparison.Ordinal);
            return false;
        }
        Waiting=false;
        Unlocked=string.Equals(line,"1919810",StringComparison.Ordinal);
        return Unlocked;
    }
}

// The scene's eye (priority 10) remains the baseline. The tape (20) is layered last.
// Only lift the gallery. A constant exposure there avoids pumping as lamps pass
// through the view. Both sides of a folded passage reach zero before the warp.
public static class HallLight
{
    public const float DefaultLevel=.75f;
    public const float BrightEV=4.05f, Diffuse=2.4f, Contrast=-8f;
    public static float Weight(float z,bool inside,float level)
    {
        if(inside || level<=0)return 0;
        float edge=(16.75f-Math.Abs(z))/2.75f;
        if(edge<=0)return 0;
        float amount=Math.Min(1f,level);
        if(edge>=1)return amount;
        return amount*edge*edge*(3f-2f*edge);
    }
    public static void Configure(VolumeProfile profile)
    {
        var exposure=profile.Add<Exposure>();
        exposure.mode.Override(ExposureMode.Fixed);
        exposure.fixedExposure.Override(BrightEV);
        profile.Add<IndirectLightingController>().indirectDiffuseLightingMultiplier.Override(Diffuse);
        profile.Add<ColorAdjustments>().contrast.Override(Contrast);
        // Keep the yellow paper warm without turning the white ceiling orange.
        var balance=profile.Add<WhiteBalance>();
        balance.temperature.Override(-16f);
        balance.tint.Override(-10f);
    }
}

// Every edge bends twice. At its blind midpoint the room to either side is
// hidden by a 2.4 m return. Move the observer by translation only; never turn it.
// The baked room pool stays fixed in size regardless of the distance travelled.
public sealed class EndlessHall
{
    public const int Count=16;
    public static readonly Vector3 Stage=new Vector3(108,0,0);
    public static readonly Vector2Int[] Axes={Vector2Int.right,Vector2Int.up,Vector2Int.left,Vector2Int.down};
    public static readonly string[] Names={"错位隔间","密柱厅","长廊群","空旷高厅","渗水区","停电区","重复隔间","低矮夹层","旋廊","下沉大厅","超长轴廊","折尺隔墙","低口暗间","高槛内厅","夹缝密室","抬升岛厅"};
    public bool Inside {get;private set;}
    public Vector2Int Cell {get;private set;}
    public int Kind {get;private set;}
    public int Turn {get;private set;}
    public int Rolls {get;private set;}
    public int Changes {get;private set;}
    public bool Changed {get;private set;}
    public int Chances(double sanity)=>45+Mathf.RoundToInt((100-Mathf.Clamp((float)sanity,0,100))*.35f);
    public bool Wet(Vector3 p)=>Inside&&Kind==4&&Core(p,9.6f);
    public Sanity.Zone Region(Vector3 p,bool dark)
    {
        if(Kind!=10&&!Core(p,9.6f))return Sanity.Zone.Passage;
        if(Kind==5||dark)return Sanity.Zone.Unlit;
        return Kind==4?Sanity.Zone.Damp:Sanity.Zone.Hall;
    }
    static bool Core(Vector3 p,float extent)=>Mathf.Abs(p.x-Stage.x)<extent&&Mathf.Abs(p.z-Stage.z)<extent;
    readonly uint seed;
    readonly int worldKey;
    // One central fault, one lateral fault. The saved world key is their only seed.
    public int ExitPair {
        get {
            uint h=Mix(seed^0xA53151D3u);
            int inner=(int)(h&3);if(inner==3)inner=5;
            return (1<<inner)|(1<<((h&4)==0?3:4));
        }
    }
    // Only changed addresses need storage. Evict oldest anomalies back to the
    // deterministic base map after 256 distinct altered rooms, not every step.
    readonly Dictionary<Vector2Int,int> altered=new Dictionary<Vector2Int,int>();
    readonly Queue<Vector2Int> age=new Queue<Vector2Int>();
    bool armed;
    int misses;
    public EndlessHall(int key)
    {
        seed=unchecked((uint)key);
        worldKey=key;
    }
    // A five-colour lattice puts each neighbour in a different family from
    // the centre AND from the other three exits. A room is rolled only once.
    static readonly int[] order={0,10,1,7,14, 9,2,6,13,5, 11,4,15,3,8,12};
    static uint Mix(uint h)
    {
        unchecked{h=(h^(h>>16))*0x7feb352du;h=(h^(h>>15))*0x846ca68bu;return h^(h>>16);}
    }
    static int Mod(int a,int d)=>((a%d)+d)%d;
    uint Hash(Vector2Int a)=>Mix(unchecked(seed^(uint)a.x*0x9E3779B9u^(uint)a.y*0x85EBCA77u));
    int Band(Vector2Int a)=>Mod(Mod(a.x,5)+2*Mod(a.y,5)+(int)(seed%5),5);
    int Pick(Vector2Int a,uint h,int avoid=-1)
    {
        int family=Band(a);
        int count=family==0?4:3;
        int slot=(int)(h%(uint)count);
        int k=order[family+5*slot];
        if(k==avoid)k=order[family+5*((slot+1+(int)((h>>8)%(uint)(count-1)))%count)];
        return k+Count*(int)((h>>12)&3);
    }
    public int Resolve(Vector2Int address)=>altered.TryGetValue(address,out var v)?v:Pick(address,Hash(address));
    // Pair selected north/south exits five columns apart. The inverse looks
    // up the same edge, with no fresh random roll, including at negative X.
    public Vector2Int Neighbour(Vector2Int a,int side)
    {
        var dst=a+Axes[side];
        if((side&1)==0)return dst;
        int x=Mod(a.x,10)<5?a.x:a.x-5;
        var edge=new Vector2Int(x,Math.Min(a.y,dst.y));
        if(Math.Abs((long)x)>1&&Math.Abs((long)x+5)>1&&Hash(edge)%5==0)
            dst.x=a.x==x?x+5:x;
        return dst;
    }
    // The visual variant belongs to the undirected edge, not the room.
    public int Lining(int side)
    {
        if(side==4)return 4;
        if(side==5)return 5;
        if(Cell==Vector2Int.zero&&side==2)return 4;
        if(Cell==Vector2Int.left&&side==0)return 5;
        uint h=Hash(side<2?Cell:Neighbour(Cell,side));
        if((side&1)!=0)return (h&4)==0?1:3;
        int slot=(int)(h&3);return slot<2?slot*2:slot+2;
    }
    public void Exhibit(int kind)
    {
        // Isolated F8 session. Pick an actual virtual address of this family.
        Inside=true;Kind=kind;Turn=0;armed=false;
        for(int i=0;i<5;i++)
        {
            Cell=new Vector2Int(10+i,10);
            if(Band(Cell)==Array.IndexOf(order,kind)%5)break;
        }
        altered[Cell]=kind;age.Enqueue(Cell);
    }
    void Leave(double sanity)
    {
        Changed=false;
        if(!armed)return;
        armed=false;Rolls++;
        // The roll is a pure function of run + address + departures, even after a reload.
        var roll=Mix(unchecked(Hash(Cell)^(uint)Rolls*0xc2b2ae35u));
        if(roll%100>=Chances(sanity)&&++misses<3)return;
        if(!altered.ContainsKey(Cell))
        {
            if(age.Count>=256)altered.Remove(age.Dequeue());
            age.Enqueue(Cell);
        }
        altered[Cell]=Pick(Cell,Mix(roll+17u),Kind);
        misses=0;Changes++;Changed=true;
    }
    // Keep the last few room silhouettes distinct without changing reciprocal exits.
    readonly Queue<int> recent=new Queue<int>();
    int NextSector()
    {
        int recipe=Resolve(Cell);
        if(!altered.ContainsKey(Cell)&&recent.Contains(recipe%Count))
        {
            int family=Band(Cell),n=family==0?4:3;
            int start=Array.IndexOf(order,recipe%Count)/5;
            for(int i=1;i<n;i++)
            {
                int k=order[family+5*((start+i)%n)];
                if(recent.Contains(k))continue;
                recipe=k+(recipe/Count)*Count;
                if(age.Count>=256)altered.Remove(age.Dequeue());
                altered[Cell]=recipe;age.Enqueue(Cell);break;
            }
        }
        if(recent.Count==6)recent.Dequeue();
        recent.Enqueue(recipe%Count);return recipe;
    }
    [Serializable] public class Snapshot
    {
        public int key,rolls,changes,misses;
        public bool inside,armed;
        public Vector2Int cell;
        public Vector2Int[] addresses;
        public int[] rooms,history;
    }
    public Snapshot Capture()
    {
        var a=age.ToArray();var r=new int[a.Length];
        for(int i=0;i<a.Length;i++)r[i]=altered[a[i]];
        return new Snapshot{key=worldKey,inside=Inside,cell=Cell,armed=armed,rolls=Rolls,
            changes=Changes,misses=misses,addresses=a,rooms=r,history=recent.ToArray()};
    }
    public static EndlessHall Restore(Snapshot v)
    {
        if(v==null||v.addresses==null||v.rooms==null||v.history==null||
            v.history.Length>6||v.addresses.Length!=v.rooms.Length||v.rooms.Length>256)return null;
        var h=new EndlessHall(v.key){Inside=v.inside,Cell=v.cell,armed=v.armed,
            Rolls=v.rolls,Changes=v.changes,misses=v.misses};
        for(int i=0;i<v.rooms.Length;i++)
        {
            var a=v.addresses[i];int r=v.rooms[i];
            if(r<0||r>=Count*4||h.altered.ContainsKey(a))return null;
            h.age.Enqueue(a);h.altered[a]=r;
        }
        foreach(int k in v.history)h.recent.Enqueue(k);
        if(h.Inside){int r=h.Resolve(h.Cell);h.Kind=r%Count;h.Turn=r/Count;}
        return h;
    }
    public int Signature=>unchecked((int)Mix(Hash(Cell)^(uint)(Kind+Turn*Count)*0x27d4eb2du))&0x7fffffff;

    public static Vector3 Socket(bool outer,int side)
    {
        var n=Axes[side];
        if(!outer)return new Vector3(side==0?33f:-29.4f,0,-5.4f);
        return Stage+new Vector3(n.x,0,n.y)*9.6f;
    }
    public bool Cross(Vector3 p,double sanity,out Vector3 dst)
    {
        dst=p;
        if(Inside&&Core(p,9.1f)){armed=true;return false;}
        for(int side=0;side<4;side+=Inside?1:2)
        {
            var axis=Axes[side];
            Vector3 n=new Vector3(axis.x,0,axis.y),along=new Vector3(-axis.y,0,axis.x);
            var rel=p-Socket(Inside,side);
            float r=Vector3.Dot(rel,n),s=Vector3.Dot(rel,along);
            // 4.1 m/s x capped 60 ms = 24.6 cm. A deadband prevents double-firing.
            if(r<2.4f||r>4.8f||s<.04f||s>.5f)continue;
            if(!Inside)
            {
                Cell=side==0?Vector2Int.zero:Vector2Int.left;Inside=true;
                Changed=false;armed=false;
            }
            else
            {
                Leave(sanity);
                // The fixed gallery replaces exactly one reciprocal edge.
                Inside=!(Cell==Vector2Int.zero&&side==2 || Cell==Vector2Int.left&&side==0);
                if(Inside)Cell=Neighbour(Cell,side);
            }
            dst=Socket(Inside,(side+2)%4)-n*(7.2f-r)+along*s+Vector3.up*p.y;
            if(Inside)
            {
                int recipe=NextSector();
                Kind=recipe%Count;Turn=recipe/Count;
            }
            return true;
        }
        return false;
    }
}

[RequireComponent(typeof(CharacterController))]
public sealed partial class HdrpWalk : MonoBehaviour
{
    public Camera eye;
    public Volume tape;
    public Light torch;
    public GameObject seal;
    public AudioClip whispers;
    public GameObject sockets;
    public GameObject[] leaves;
    public GameObject[] liners;
    EndlessHall stream;
    GameObject activeLeaf;
    readonly List<Transform> bulbs=new List<Transform>(),coldBulbs=new List<Transform>();
    GameObject[,] liningPool;
    readonly int[] liningNow={-1,-1,-1,-1,-1,-1};
    void PrepareSleeves()
    {
        // Reuse shared meshes/materials, and explicitly restore baked atlas
        // bindings which Unity does not serialize into instantiated clones.
        liningPool=new GameObject[6,6];
        for(int index=0;index<6;index++)
        {
            // The atlas already carries these fully baked rectangular lights.
            // An instantiated Light can lose its bakingOutput and double-light
            // the same surface for the far half of the turn. Keep meshes only.
            foreach(var lamp in liners[index].GetComponentsInChildren<Light>(true))lamp.enabled=false;
            liners[index].SetActive(false);
        }
        for(int i=0;i<6;i++)for(int j=0;j<6;j++)
        {
            if((i==1||i==3)!=(j==1||j==3))continue;
            var copy=i==j?liners[i]:Instantiate(liners[j],liners[i].transform.position,Quaternion.identity);
            if(i!=j)
            {
                copy.name="Edge "+i+" / lining "+j;
                var source=liners[j].GetComponentsInChildren<Renderer>(true);
                var render=copy.GetComponentsInChildren<Renderer>(true);
                for(int m=0;m<render.Length;m++)
                {
                    render[m].lightmapIndex=source[m].lightmapIndex;
                    render[m].lightmapScaleOffset=source[m].lightmapScaleOffset;
                }
            }
            liningPool[i,j]=copy;
            foreach(var t in copy.GetComponentsInChildren<Transform>(true))
                if(t.name.StartsWith("Recessed frame ",StringComparison.Ordinal))bulbs.Add(t);
                else if(t.name.StartsWith("Cold tube ",StringComparison.Ordinal))coldBulbs.Add(t);
        }
    }
    void MatchSleeves()
    {
        if(liningPool==null)return;
        for(int i=0;i<6;i++)
        {
            int n=(i<4)!=stream.Inside?-1:stream.Lining(i);
            if(n==liningNow[i])continue;
            if(n>=0)liningPool[i,n].SetActive(true);
            if(liningNow[i]>=0)liningPool[i,liningNow[i]].SetActive(false);
            liningNow[i]=n;
        }
    }
    void RebaseView(Vector3 translation)
    {
        // All sockets preserve world axes. Rebase the HDRP camera-relative
        // history by just the discontinuity; keep actual walking and look deltas.
        var camera=HDCamera.GetOrCreate(eye);
        var v=camera.mainViewConstants;
        v.worldSpaceCameraPos+=translation;
        v.prevWorldSpaceCameraPos+=translation;
        v.prevPrevWorldSpaceCameraPos+=translation;
        camera.mainViewConstants=v;
        echoes?.OnSeam();ClearApparition();
    }
    void InitStream()
    {
        PrepareSleeves();
        // Scan only once, while authored rooms still have their bake poses.
        foreach(var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if(t.name.StartsWith("Recessed frame ",StringComparison.Ordinal))bulbs.Add(t);
            else if(t.name.StartsWith("Cold tube ",StringComparison.Ordinal))coldBulbs.Add(t);
        foreach(var leaf in leaves)
        {
            leaf.SetActive(false);
            leaf.transform.position=EndlessHall.Stage;
        }
        stream=new EndlessHall(Guid.NewGuid().GetHashCode());
        ShowSector();
    }
    void ShowSector()
    {
        trailDirty=true;
        if(!sockets){kit?.Dress();return;}
        var prior=activeLeaf;
        MatchSleeves();
        sockets.SetActive(stream.Inside);
        activeLeaf=stream.Inside?leaves[stream.Kind]:null;
        if(activeLeaf)
        {
            activeLeaf.transform.rotation=Quaternion.Euler(0,90*stream.Turn,0);
            activeLeaf.SetActive(true);
        }
        if(prior&&prior!=activeLeaf)prior.SetActive(false);
        lights.Clear();failed.Clear();
        foreach(var bulb in bulbs)if(bulb.gameObject.activeInHierarchy)lights.Add(bulb.position-Vector3.up*.1f);
        foreach(var bulb in coldBulbs)if(bulb.gameObject.activeInHierarchy)failed.Add(bulb.position-Vector3.up*.17f);
        kit?.Dress();
        ChangeResidue();
        scanTimer=0;
    }

    RedRoomClock red;
    Sanity sanity;
    readonly List<Vector3> failed=new List<Vector3>();
    bool pinSan;
    float notice=5f;
    bool Dead => red.Inside?red.Dead:sanity.Lost;
    AudioSource nearVoice,distantVoice;
    bool wantsTorch,restarting;
    float voiceLevel;

    // X, Z, heading. All candidates are also physically checked in the final room.
    public static readonly Vector3[] Starts={
        new Vector3(-1.85f,-9.37f,14), new Vector3(-6.2f,-6.1f,26),
        new Vector3(3.25f,-7.45f,-11), new Vector3(-2.75f,2.75f,47),
        new Vector3(-7.05f,7.55f,-13), new Vector3(1.6f,10.45f,174),
        new Vector3(7.7f,-1.38f,-80), new Vector3(8.32f,-12.25f,128),
        new Vector3(-15.9f,-9f,-90), new Vector3(-27.9f,6.8f,95),
        new Vector3(16.55f,7.8f,120), new Vector3(25.5f,-4.7f,0)
    };
    public static bool SafeStart(Vector3 pose)
    {
        var p=new Vector3(pose.x,0,pose.y);
        Vector3 ahead=Quaternion.Euler(0,pose.z,0)*Vector3.forward;
        return Physics.Raycast(p+Vector3.up*.45f,Vector3.down,.55f,~0,QueryTriggerInteraction.Ignore)
            && !Physics.CheckCapsule(p+Vector3.up*.52f,p+Vector3.up*1.44f,.47f,~0,QueryTriggerInteraction.Ignore)
            && !Physics.SphereCast(p+Vector3.up*1.55f,.12f,ahead,out _,1.45f,~0,QueryTriggerInteraction.Ignore);
    }

    const string Key="L0.Walk.";
    CharacterController body;
    FoldPath path;
    AudioSource foot,bed,local;
    AudioClip[] steps;
    AudioClip drone,coil;
    readonly List<Vector3> lights=new List<Vector3>();
    float pitch,stride,seconds,fps,elapsed,scanTimer,nearMix,pan;
    int samples,lastStep=-1;
    bool paused,monitor,muted,recording;
    float hum,gait,sensitivity;
    Font uiFont;
    bool chinese;
    GUIStyle label,button;
    static readonly Color Amber=new Color(.89f,.78f,.44f,1);

    enum Overlay { Pause, Console, Cheats }
    static CommandGate gate;
    Overlay overlay;
    string line="";
    bool retry,openedPaused,coordinates,practice,blocked;
    int inputFrame;
    // Distances are in metres. A doorway rule is independent of capsule
    // penetration tolerance, sprint speed, ducking, and the direction of entry.
    const float Stand=1.78f, Crouch=1.18f, NormalR=.27f, SideR=.175f;
    enum GapMode { Open, Shoulders, Squeeze, Closed }
    static GapMode Clearance(float width)
    {
        if(width<.3999f)return GapMode.Closed;
        if(width<.6499f)return GapMode.Squeeze;
        return width<.8999f?GapMode.Shoulders:GapMode.Open;
    }
    struct Gap
    {
        public Transform frame;
        public Vector3 center,axis;
        public float half,width,top;
        public GapMode rule;
        public Vector3 Forward=>frame.TransformDirection(axis);
        public Vector3 At=>frame.TransformPoint(center);
    }
    struct Motion
    {
        public bool side,back,ground,blocked,latch;
        public int slot;
        public float speed,sign,lean,elapsed,bearing;
    }
    Motion motion;
    readonly List<Gap> gaps=new List<Gap>();
    readonly Collider[] headHits=new Collider[24];
    AudioSource fabric,breathing;
    string actionHint;
    bool landed;
    static void Lid(Transform holder,Vector3 centre,float w,float d,float h)
    {
        var c=holder.gameObject.AddComponent<BoxCollider>();
        c.center=centre+Vector3.up*(h+.05f);c.size=new Vector3(w,.10f,d);
    }
    void ProbeGaps()
    {
        body.minMoveDistance=0;
        gaps.Clear();
        // Scan once at the original, non-overlapping bake poses. Keep results
        // in local space so inactive or rotated rooms cannot move a live gate.
        Physics.SyncTransforms();
        var walls=new List<BoxCollider>();
        foreach(var c in UnityEngine.Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
        {
            if(!c.enabled||c.isTrigger||c.bounds.max.y<1.74f||c.bounds.min.y>.12f)continue;
            walls.Add(c);
        }
        for(int i=0;i<walls.Count;i++)for(int j=0;j<i;j++)
        {
            var a=walls[i].bounds;var b=walls[j].bounds;
            for(int k=0;k<=2;k+=2)
            {
                int l=2-k;
                float lo=Mathf.Max(a.min[l],b.min[l]),hi=Mathf.Min(a.max[l],b.max[l]);
                float left=Mathf.Min(a.max[k],b.max[k]),right=Mathf.Max(a.min[k],b.min[k]);
                float width=right-left;
                if(width<=0 || width>=.9f || hi-lo<.001f)continue;
                var origin=new Vector3();
                origin[k]=(right+left)*.5f;origin[l]=(lo+hi)*.5f;
                var frame=walls[i].transform;
                gaps.Add(new Gap{frame=frame,center=frame.InverseTransformPoint(origin),
                    axis=frame.InverseTransformDirection(k==0?Vector3.forward:Vector3.right),
                    half=(hi-lo)*.5f,width=width,top=Mathf.Min(a.max.y,b.max.y),rule=Clearance(width)});
            }
        }
        // A jump can start on a divider or platform, not just the carpet.
        // Seal the whole deck, including the cut-outs for lights.
        var shell=GameObject.Find("Collision / 30 x 30 m + flanks");
        if(shell)
        {
            Lid(shell.transform,Vector3.zero,30,30,2.82f);
            foreach(int sign in new[]{-1,1})
                Lid(shell.transform,new Vector3(0,0,18*sign),19.2f,6,2.82f);
            Lid(shell.transform,new Vector3(2.4f,0,25.5f),14.4f,9,2.82f);
            Lid(shell.transform,new Vector3(24,0,0),18,24,4.02f);
            Lid(shell.transform,new Vector3(-22.2f,0,-6),14.4f,12,2.82f);
            Lid(shell.transform,new Vector3(-22.2f,0,6),14.4f,12,2.28f);
            Lid(shell.transform,new Vector3(36.6f,0,-5.4f),7.2f,9.6f,2.24f);
            Lid(shell.transform,new Vector3(-33,0,-5.4f),7.2f,9.6f,2.24f);
        }
        foreach(var n in EndlessHall.Axes)
            Lid(sockets.transform,new Vector3(n.x*13.2f,0,n.y*13.2f),n.x==0?9.6f:7.2f,n.x==0?7.2f:9.6f,2.24f);
        foreach(var leaf in leaves)
        {
            var panels=leaf.transform.Find("Mineral panels");
            if(!panels)continue;
            float h=panels.GetComponent<Renderer>().bounds.min.y-leaf.transform.position.y;
            // Parent to the room, so activation and quarter turns move the lid too.
            Lid(leaf.transform,Vector3.zero,19.2f,19.2f,h);
            // The long gallery has two extra floor slabs outside the central square.
            // Mirror only these deck footprints, never the space between exits.
            foreach(var slab in leaf.GetComponentsInChildren<BoxCollider>(true))
            {
                var q=slab.center;
                if(Mathf.Abs(q.z)<=9.6f || !Mathf.Approximately(q.y+slab.size.y*.5f,0f))continue;
                Lid(leaf.transform,new Vector3(q.x,0,q.z),slab.size.x,slab.size.z,h);
            }
        }
        Physics.SyncTransforms();
    }
    int NearestGap()
    {
        float best=float.MaxValue;
        int index=-1;
        for(int i=0;i<gaps.Count;i++)
        {
            var g=gaps[i];if(!g.frame.gameObject.activeInHierarchy)continue;
            var offset=transform.position-g.At;
            if(offset.y>g.top)continue;
            var axis=g.Forward;
            float across=Mathf.Abs(Vector3.Dot(offset,Vector3.Cross(Vector3.up,axis)));
            float distance=Mathf.Max(0,Mathf.Abs(Vector3.Dot(offset,axis))-g.half);
            if(across>g.width*.5f+.16f||distance>.95f)continue;
            float score=across+distance;
            if(score<best){index=i;best=score;}
        }
        return index;
    }
    bool Fits(float height,float radius)
    {
        // Ignore our own controller. Leave a few millimetres above the floor
        // and a small safety margin at the crown for re-expansion.
        var p=transform.position;
        int count=Physics.OverlapCapsuleNonAlloc(p+Vector3.up*(radius+.018f),
            p+Vector3.up*(height-radius+.012f),radius-.012f,headHits,~0,QueryTriggerInteraction.Ignore);
        if(count==headHits.Length)return false;
        for(int i=0;i<count;i++)if(headHits[i]!=body)return false;
        return true;
    }
    void FitPosture(float h,float r)
    {
        if(Mathf.Abs(body.radius-r)>.0001f)body.radius=r;
        if(Mathf.Abs(body.height-h)>.0001f)body.height=h;
        var centre=Vector3.up*(h*.5f);
        if(body.center!=centre)body.center=centre;
    }
    void HeadPose()
    {
        float f=motion.lean;
        eye.transform.localPosition=new Vector3(.026f*f,body.height-.16f-.035f*f,.072f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(53,85,pitch)));
        eye.transform.localRotation=Quaternion.Euler(pitch,0,-5.5f*f);
    }
    void SideSound(float dt,float metres)
    {
        SuitCycle(dt);
        if(!fabric||!breathing)return;
        float gain=muted?0:gait;
        float level=motion.side?gain:0;
        float pressure=Mathf.Clamp01(motion.elapsed/3);
        void Fade(AudioSource a,float target)
        {
            if(target>0&&!a.isPlaying)a.Play();
            a.volume=muted?0:Mathf.MoveTowards(a.volume,target,dt*.83f);
            if(a.volume<=0&&a.isPlaying)a.Stop();
        }
        fabric.pitch=.95f+.095f*clothSnap+.043f*breathLoad;
        Fade(fabric,gain*((kit?.ClothLevel??0)+.13f*clothSnap+.032f*breathLoad)+level*Mathf.Clamp01(metres/Mathf.Max(.001f,dt*.55f))*.47f);
        float effort=1-Mathf.SmoothStep(0,1,Mathf.Clamp01(Energy/36));
        effort=Mathf.Max(effort,breathLoad*(.87f+.13f*Mathf.Sin(breathAngle)));
        breathing.pitch=.972f+.17f*effort+.022f*Mathf.Sin(breathAngle);
        Fade(breathing,Mathf.Max(gain*((kit?.BreathLevel??0)+.26f*effort),level*(.18f+.31f*pressure)));
    }
    // Called by Update and the editor's physical clearance specimens.
    bool AdvanceBody(float dt,Vector3 input,bool sprint,bool ctrl,bool jump,bool use,float yaw,float look)
    {
        actionHint=null;landed=false;
        if(dt<=0)return false;
        Vector3 before=transform.position;
        bool startedSide=motion.side;
        if(!use)motion.latch=false;
        int near=motion.side?motion.slot:NearestGap();
        Gap g=near>=0?gaps[near]:default;
        Vector3 axis=near>=0?g.Forward:Vector3.forward, right=Vector3.Cross(Vector3.up,axis);
        Vector3 offset=near>=0?before-g.At:Vector3.zero;
        float along=Vector3.Dot(offset,axis),side=Vector3.Dot(offset,right);
        float sign=along>0?-1:1;
        bool shouldered=near>=0&&g.rule==GapMode.Shoulders;
        bool narrow=near>=0&&(g.rule==GapMode.Squeeze||g.rule==GapMode.Closed);
        if(!motion.side)
        {
            transform.Rotate(0,yaw,0);
            if(narrow&&Vector3.Dot(transform.forward,axis*sign)>.53f)
            {
                if(g.rule==GapMode.Closed)actionHint=L("缝隙过窄，无法通过","Too narrow");
                else
                {
                    actionHint=L("长按 E  侧身挤过","Hold E to squeeze through");
                    if(use&&!motion.latch&&motion.ground&&!ctrl&&body.height>Stand-.01f&&Mathf.Abs(side)<.33f)
                    {
                        motion.side=true;motion.sign=sign;motion.slot=near;motion.back=false;
                        motion.elapsed=0;motion.bearing=Quaternion.LookRotation(axis*sign).eulerAngles.y;
                    }
                }
            }
        }
        bool duck=ctrl&&!motion.side;
        motion.blocked=!duck&&body.height<Stand-.001f&&!Fits(Stand,NormalR);
        if(motion.blocked)duck=true;
        float height=Mathf.MoveTowards(body.height,duck?Crouch:Stand,3.6f*dt);
        FitPosture(height,motion.side?SideR:NormalR);
        bool down=duck||height<Stand-.001f;
        if(Pursued())Adrenaline(); // clear pre-chase exhaustion before testing sprint/jump
        bool fast=sprint&&input.sqrMagnitude>.01f&&!shift.winded&&Energy>0&&!shouldered&&!narrow&&!down&&!motion.side;
        bool takeoff=jump&&Energy>=12&&motion.ground&&!down&&!motion.side&&!narrow;
        if(takeoff){motion.speed=5.6f;motion.ground=false;stride=0;}
        pitch=Mathf.Clamp(pitch-look,-87,87);
        Vector3 step;
        if(motion.side)
        {
            motion.elapsed+=dt;
            // Even if E is released at the narrowest point, keep the small
            // capsule until the player is safely back on the near side.
            if(!use||input.z<-.1f)motion.back=true;
            float delta=Mathf.DeltaAngle(motion.bearing,transform.eulerAngles.y);
            float wanted=Mathf.Clamp(delta+yaw,-24,24);
            transform.rotation=Quaternion.Euler(0,motion.bearing+Mathf.MoveTowards(delta,wanted,165*dt),0);
            pitch=Mathf.MoveTowards(pitch,Mathf.Clamp(pitch,-49,49),150*dt);
            float align=Mathf.Clamp(-side,-1.3f*dt,1.3f*dt);
            float speed=Mathf.Abs(side)>.055f?0:(motion.back?-.86f:.72f);
            step=right*align+axis*(motion.sign*speed*dt);
            actionHint=null;
        }
        else
        {
            float speed=down?1.14f:shouldered?1.42f:fast?(Food>0?4.1f:3.3f):2.15f;
            step=transform.TransformDirection(input.normalized)*speed*dt;
            if(narrow)
            {
                // Only stop the component into the opening. Let the player
                // slide sideways along the wall, turn around or move away.
                float toward=Vector3.Dot(step,axis)*sign;
                float max=Mathf.Max(0,Mathf.Abs(along)-g.half-.295f);
                if(toward>max)step-=axis*(sign*(toward-max));
            }
        }
        if(motion.ground)motion.speed=-2;
        float dy=motion.ground?-2*dt:(motion.speed-9.8f*dt)*dt;
        if(!motion.ground)motion.speed=Mathf.Max(-18,motion.speed-19.6f*dt);
        float stairs=motion.ground&&!motion.side?.22f:0;
        if(Mathf.Abs(body.stepOffset-stairs)>.001f)body.stepOffset=stairs;
        var flags=body.Move(step+Vector3.up*dy);
        if((flags&CollisionFlags.Above)!=0&&motion.speed>0)motion.speed=0;
        bool floor=(flags&CollisionFlags.Below)!=0&&dy<=0;
        landed=floor&&!motion.ground&&motion.speed< -2.8f;
        motion.ground=floor;
        if(floor)motion.speed=-2;
        Vector3 moved=transform.position-before;moved.y=0;
        if(motion.side)
        {
            float progress=Vector3.Dot(transform.position-g.At,axis)*motion.sign;
            if((motion.back?-progress:progress)>g.half+.46f&&Fits(Stand,NormalR))
            {
                motion.side=false;motion.latch=true;actionHint=null;
                FitPosture(Stand,NormalR);stride=0;
            }
        }
        else if(floor)stride+=moved.magnitude;
        float target=motion.side?1:shouldered?.26f:0;
        motion.lean=Mathf.MoveTowards(motion.lean,target,dt*4);
        travelSpeed=moved.magnitude/dt;
        forwardIntent=input.z>.2f&&!motion.side&&!startedSide&&!motion.blocked;
        rushing=fast&&forwardIntent;
        approachSpeed=forwardIntent?Mathf.Max(0,-moved.z/dt):0;
        fast=fast&&travelSpeed>.1f;
        Exert(dt,fast,takeoff,travelSpeed>.1f);
        HeadPose();SideSound(dt,moved.magnitude);
        if(!motion.side&&!startedSide&&stream!=null)CrossSeam();
        return fast;
    }

    // The director only affects perception. Route selection, the SAN clock,
    // enemy-free collision and the red room timer never depend on an event.
    EchoDirector echoes;
    sealed class EchoDirector
    {
        enum Cue { None, Steps, Air, Row, Murmur, Door }
        readonly HdrpWalk p;
        readonly System.Random rng=new System.Random(Guid.NewGuid().GetHashCode());
        readonly AudioSource track,ear;
        readonly GameObject root,threshold;
        readonly Volume unease,dimmer;
        readonly GameObject[] shades=new GameObject[36];
        readonly List<Vector3> lamps=new List<Vector3>();
        readonly Material soot,glint;
        Cue cue,previous;
        int beat,sequence,retries;
        float time,rest=17f,next,duration;
        bool demo;
        Vector3 wave;
        public string Caption
        {
            get
            {
                if(!demo)return null;
                switch(cue)
                {
                    case Cue.Steps:return p.L("墙后脚步","Footsteps");
                    case Cue.Air:return p.L("身后呼吸","Breath");
                    case Cue.Row:return p.L("逐排熄灯","Lights out");
                    case Cue.Murmur:return p.L("低理智幻觉","Low SAN");
                    case Cue.Door:return p.L("录像机异象 · 按 V 对比","Tape only / V");
                    default:return p.L("异常连测 · 沿长廊看向尽头","Watch the far end");
                }
            }
        }
        public EchoDirector(HdrpWalk player)
        {
            p=player;
            root=new GameObject("Perception / temporary");root.hideFlags=HideFlags.DontSave;
            AudioSource Channel(string name,bool spatial)
            {
                var go=new GameObject(name);go.transform.SetParent(root.transform,false);
                var a=go.AddComponent<AudioSource>();a.playOnAwake=false;a.volume=0;
                a.spatialBlend=spatial?.94f:0;a.dopplerLevel=0;
                a.rolloffMode=AudioRolloffMode.Linear;a.minDistance=2.4f;a.maxDistance=17f;
                return a;
            }
            track=Channel("Beyond the corner",true);ear=Channel("At shoulder",false);
            Volume Grade(string name,int priority)
            {
                var node=new GameObject(name);node.transform.SetParent(root.transform,false);
                node.layer=p.tape.gameObject.layer;
                var v=node.AddComponent<Volume>();v.isGlobal=true;v.priority=priority;v.weight=0;
                v.sharedProfile=ScriptableObject.CreateInstance<VolumeProfile>();return v;
            }
            unease=Grade("Derealisation",23);dimmer=Grade("Failing ballast",24);
            var profile=unease.sharedProfile;
            profile.Add<Vignette>().intensity.Override(.48f);
            profile.Add<ChromaticAberration>().intensity.Override(.16f);
            profile.Add<ColorAdjustments>().saturation.Override(-39);
            dimmer.sharedProfile.Add<ColorAdjustments>().postExposure.Override(-.85f);
            Material Finish(string label,Color color)
            {
                var src=GameObject.Find(label).GetComponent<MeshRenderer>().sharedMaterial;
                var m=new Material(src){hideFlags=HideFlags.DontSave};
                m.SetColor("_BaseColor",color);return m;
            }
            soot=Finish("Rubber skirting",new Color(.006f,.004f,.003f));
            glint=Finish("Prismatic diffuser",new Color(.72f,.59f,.35f));
            glint.SetColor("_EmissiveColor",new Color(11,7,2));
            threshold=new GameObject("A door never seen by eye");
            threshold.transform.SetParent(root.transform,false);
            Piece(threshold.transform,new Vector3(0,1,0),new Vector3(.83f,2,.022f),soot);
            Piece(threshold.transform,new Vector3(.359f,.97f,.014f),new Vector3(.014f,1.94f,.01f),glint);
            Piece(threshold.transform,new Vector3(.018f,.021f,.015f),new Vector3(.7f,.015f,.01f),glint);
            threshold.SetActive(false);
            for(int i=0;i<shades.Length;i++)
            {
                shades[i]=Piece(root.transform,Vector3.zero,new Vector3(1.15f,.018f,.55f),soot);
                shades[i].SetActive(false);
            }
        }
        static GameObject Piece(Transform parent,Vector3 point,Vector3 scale,Material material)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.GetComponent<Collider>().enabled=false;g.transform.SetParent(parent,false);
            g.transform.localPosition=point;g.transform.localScale=scale;
            var r=g.GetComponent<Renderer>();r.sharedMaterial=material;
            r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
            return g;
        }
        bool PlaceDoor()
        {
            var floor=p.transform.position;
            var start=floor+Vector3.up*1.04f;
            foreach(int angle in new[]{0,-14,14,-27,27,-39,39})
            {
                var ray=Quaternion.Euler(0,angle,0)*p.transform.forward;
                if(!Physics.Raycast(start,ray,out var hit,34,~0,QueryTriggerInteraction.Ignore)
                    ||hit.distance<2.75f||Mathf.Abs(hit.normal.y)>.1f)continue;
                var across=Vector3.Cross(Vector3.up,hit.normal);
                bool clear=true;
                foreach(int s in new[]{-1,1})
                {
                    var edge=hit.point+across*(s*.43f)+hit.normal*.16f;
                    foreach(float y in new[]{-.80f,.89f})
                        if(!Physics.Raycast(edge+Vector3.up*y,-hit.normal,.23f,~0,QueryTriggerInteraction.Ignore))clear=false;
                }
                if(!clear||!Physics.Raycast(hit.point+hit.normal*.12f,Vector3.down,out var bottom,1.6f))continue;
                var q=hit.point+hit.normal*.041f;q.y=bottom.point.y+.014f;
                threshold.transform.SetPositionAndRotation(q,Quaternion.LookRotation(hit.normal));return true;
            }
            return false;
        }
        void CollectRows()
        {
            lamps.Clear();
            Vector3 pos=p.transform.position;
            foreach(var q in p.lights)
            {
                var rel=q-pos;rel.y=0;
                if(rel.sqrMagnitude<25*25&&Vector3.Dot(rel,p.transform.forward)>-.35f)lamps.Add(q);
            }
            lamps.Sort((a,b)=>Vector3.Dot(b-a,p.transform.forward).CompareTo(0f));
            if(lamps.Count>shades.Length)lamps.RemoveRange(shades.Length,lamps.Count-shades.Length);
            for(int i=0;i<lamps.Count;i++)
            {
                var q=lamps[i];
                var rot=p.stream.Inside&&Mathf.Abs(q.x-EndlessHall.Stage.x)<9.61f
                        &&(Mathf.Abs(q.z)<9.61f||p.stream.Kind==10)?p.activeLeaf.transform.rotation:Quaternion.identity;
                shades[i].transform.SetPositionAndRotation(q+Vector3.up*.047f,rot);
            }
        }
        public void Rest(float delay)
        {
            if(cue!=Cue.None)previous=cue;
            cue=Cue.None;time=0;rest=delay;beat=0;
            track.Stop();ear.Stop();dimmer.weight=0;
            threshold.SetActive(false);
            for(int i=0;i<lamps.Count;i++)shades[i].SetActive(false);
            lamps.Clear();
        }
        public void OnSeam()
        {
            float weight=dimmer.weight;
            Rest(Mathf.Max(rest,demo?1.5f:6f));
            dimmer.weight=weight;
        }
        public void Begin(bool tour)
        {
            demo=tour;sequence=retries=0;unease.weight=0;Rest(tour?1.4f:12f);
        }
        void StartCue(float stress)
        {
            var pos=p.transform.position;
            Cue selected;
            if(demo)selected=(Cue)(1+(sequence++%5));
            else
            {
                selected=(Cue)rng.Next(1,6);
                if(p.recording&&previous!=Cue.Door&&rng.Next(4)==0)selected=Cue.Door;
                for(int i=0;i<5;i++)
                {
                    if(selected!=previous&&(selected!=Cue.Murmur||stress>.16f)&&(selected!=Cue.Door||p.recording))break;
                    selected=(Cue)(1+(int)selected%5);
                }
            }
            if(selected==Cue.Door&&!PlaceDoor()){rest=demo?1f:6f;if(demo&&++retries<3)sequence--;else retries=0;return;}
            time=next=0;beat=0;cue=selected;wave=p.transform.forward;duration=4;
            switch(cue)
            {
                case Cue.Steps:
                    track.transform.position=pos+Vector3.up*.15f+p.transform.forward*6+
                        p.transform.right*(rng.Next(2)==0?-4:4);
                    duration=4.5f;break;
                case Cue.Air:
                case Cue.Murmur:
                    ear.clip=cue==Cue.Air?p.breathing.clip:p.whispers;
                    ear.pitch=cue==Cue.Air?.98f:.91f;ear.volume=0;
                    ear.panStereo=rng.Next(2)==0?-.74f:.74f;
                    if(ear.clip){ear.time=Mathf.Clamp(2+rng.Next(21),0,Mathf.Max(0,ear.clip.length-duration-.12f));ear.Play();}
                    break;
                case Cue.Row:CollectRows();duration=7.6f;break;
                case Cue.Door:duration=demo?11:7;break;
            }
        }
        static float Ramp(float x)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(x));
        public void Tick(float dt)
        {
            if(p.paused)return;
            var pos=p.transform.position;
            bool danger=p.shift.calm>0||p.Dead||p.red.Inside||p.red.Blind||p.inDepot;
            float stress=Mathf.Clamp01((50-(float)p.sanity.Points)/45);
            bool inPassage=p.stream.Inside?
                ((Mathf.Abs(pos.x-EndlessHall.Stage.x)>9.25f&&Mathf.Abs(pos.z)<5.2f)
                  ||(Mathf.Abs(pos.z)>9.25f&&Mathf.Abs(pos.x-EndlessHall.Stage.x)<5.2f)):
                Mathf.Abs(pos.z)>14||pos.x>32||pos.x< -29;
            if(danger)
            {
                if(cue!=Cue.None||dimmer.weight>0)Rest(12);
                unease.weight=0;return;
            }
            track.mute=ear.mute=p.muted;
            float gain=p.muted?0:p.voiceLevel;
            float haze=stress*(.36f+.08f*Mathf.Sin(Time.time*.91f));
            if(cue==Cue.Murmur)haze+=.56f*Ramp(time)*Ramp(duration-time);
            unease.weight=Mathf.MoveTowards(unease.weight,Mathf.Clamp01(haze),dt*.85f);
            if(cue==Cue.None)
            {
                dimmer.weight=Mathf.MoveTowards(dimmer.weight,0,dt*2.5f);
                if(inPassage||p.motion.side)return;
                rest-=dt;if(rest<=0)StartCue(stress);
                if(cue==Cue.None)return;
            }
            time+=dt;
            if(cue==Cue.Steps)
            {
                if(Vector3.Distance(pos,track.transform.position)<2.8f||Vector3.Dot(track.transform.position-pos,p.transform.forward)<.5f)time=duration;
                if(time>=next&&time<duration-.56f&&p.steps!=null&&p.steps.Length>0)
                {
                    track.pitch=.83f+(float)rng.NextDouble()*.12f;
                    track.volume=gain*(.39f+stress*.17f);
                    track.PlayOneShot(p.steps[rng.Next(p.steps.Length)]);
                    next=time+.53f+(float)rng.NextDouble()*.28f;beat++;
                }
            }
            else if(cue==Cue.Air||cue==Cue.Murmur)
            {
                float envelope=Ramp(time/.85f)*Ramp((duration-time)/1.16f);
                ear.volume=gain*envelope*(cue==Cue.Air?.34f:.22f+stress*.17f);
                ear.panStereo=Mathf.Sign(ear.panStereo)*(.55f+.22f*Mathf.Sin(time*1.31f));
            }
            else if(cue==Cue.Row)
            {
                float dark=Ramp((time-.3f)/3.6f)*Ramp((duration-time)/3.1f);
                dimmer.weight=Mathf.MoveTowards(dimmer.weight,inPassage?0:dark,dt*2.5f);
                for(int i=0;i<lamps.Count;i++)
                {
                    float row=Mathf.Max(0,Vector3.Dot(lamps[0]-lamps[i],wave));
                    float lag=Mathf.Min(3.4f,Mathf.Floor(row/2.8f)*.50f);
                    bool off=time>.25f+lag&&time<duration-.45f-lag*.76f;
                    if(shades[i].activeSelf!=off)shades[i].SetActive(off);
                }
            }
            else if(cue==Cue.Door)
            {
                if(Vector3.Distance(pos,threshold.transform.position)<1.8f)time=duration;
                if(threshold.activeSelf!=p.recording)threshold.SetActive(p.recording);
            }
            if(time>=duration)Rest(demo?1.55f:Mathf.Lerp(31,12,stress)+(float)rng.NextDouble()*11);
        }
        public void Dispose()
        {
            foreach(var volume in new[]{dimmer,unease})
            {
                if(!volume||!volume.sharedProfile)continue;
                foreach(var piece in volume.sharedProfile.components)UnityEngine.Object.Destroy(piece);
                UnityEngine.Object.Destroy(volume.sharedProfile);
            }
            UnityEngine.Object.Destroy(soot);UnityEngine.Object.Destroy(glint);
            if(root)UnityEngine.Object.Destroy(root);
        }
    }

    // Direct destinations replace the old rotating list.
    struct Bookmark
    {
        public Vector3 position;
        public Quaternion facing;
        public float pitch,stride,tapeTime;
        public bool recording,torch,stats,pin;
        public Sanity sanity;
        public FoldPath route;
        public EndlessHall sectors;
        public Motion posture;
        public float bodyHeight;
    }
    Bookmark bookmark;

    void ResetConsole()
    {
        gate.Cancel();line="";retry=false;blocked=false;
        overlay=Overlay.Pause;
    }
    void OpenConsole(bool slash)
    {
        openedPaused=paused;
        ResetConsole();
        SetPause(true);
        overlay=gate.Unlocked?Overlay.Cheats:Overlay.Console;
        if(!gate.Unlocked && slash)line="/";
        inputFrame=Time.frameCount;
    }
    void Dismiss()
    {
        bool remain=openedPaused;
        ResetConsole();SetPause(remain);
    }
    void ConfirmCommand()
    {
        if(overlay!=Overlay.Console || inputFrame==Time.frameCount)return;
        bool accepted=gate.Submit(line);
        line="";retry=!accepted && !gate.Waiting;
        if(accepted)overlay=Overlay.Cheats;
        inputFrame=Time.frameCount;
    }
    void ReadCommand()
    {
        if(inputFrame==Time.frameCount)return;
        foreach(char key in Input.inputString)
        {
            if(key=='\n'||key=='\r'){ConfirmCommand();return;}
            if(key=='\b'){if(line.Length>0)line=line.Substring(0,line.Length-1);continue;}
            if(key<' '||key>'~'||line.Length>=32)continue;
            retry=false;line+=key;
        }
        if(Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter))ConfirmCommand();
    }
    bool HandleOverlay()
    {
        if(Input.GetKeyDown(KeyCode.Escape))
        {
            if(overlay==Overlay.Pause)SetPause(!paused);
            else Dismiss();
            return true;
        }
        if(pairRun){if(paused&&Input.GetKeyDown(KeyCode.M))SetSessionMute(!muted);return paused;}
        if(overlay==Overlay.Console){ReadCommand();return true;}
        if(gate.Unlocked&&Input.GetKeyDown(KeyCode.F8))
        {
            if(overlay==Overlay.Cheats)Dismiss();else OpenConsole(false);
            return true;
        }
        if(overlay==Overlay.Cheats)return true;
        if(Input.GetKeyDown(KeyCode.Slash)||Input.GetKeyDown(KeyCode.KeypadDivide)||
           Input.inputString.StartsWith("/",StringComparison.Ordinal))
        {
            OpenConsole(true);
            if(!gate.Unlocked && Input.inputString.Length>1 && Input.inputString[0]=='/')
                line=Input.inputString.Substring(0,Math.Min(32,Input.inputString.Length));
            return true;
        }
        if(paused&&Input.GetKeyDown(KeyCode.M))SetSessionMute(!muted);
        return paused;
    }
    void MoveObserver(Bookmark state)
    {
        body.enabled=false;
        seal.SetActive(false);
        LeaveCrimson();
        foot.Stop();bed.Stop();local.Stop();
        transform.SetPositionAndRotation(state.position,state.facing);
        pitch=state.pitch;eye.transform.localRotation=Quaternion.Euler(pitch,0,0);
        echoes?.Begin(false);
        stream=state.sectors;ShowSector();
        motion=state.posture;landed=false;actionHint=null;
        FitPosture(state.bodyHeight>0?state.bodyHeight:Stand,motion.side?SideR:NormalR);
        HeadPose();fabric.Stop();breathing.Stop();fabric.volume=breathing.volume=0;
        red=default;path=state.route;sanity=state.sanity;stride=state.stride;
        ResetTrace();shownPass=-1;
        RefreshHallLight();
        recording=state.recording;elapsed=state.tapeTime;tape.weight=recording?1:0;
        monitor=state.stats;pinSan=state.pin;wantsTorch=state.torch;LampPower();
        body.enabled=true;Physics.SyncTransforms();
        HDCamera.GetOrCreate(eye).Reset();
        kit?.ResetHands();
        scanTimer=nearMix=pan=0;notice=4;
        bed.pitch=1;bed.volume=local.volume=0;local.panStereo=0;
        ResetConsole();SetPause(false);
        bed.Play();local.Play();
    }
    // Each test uses the same baked map, path traversal, SAN, seal and timer.
    // A test never updates the normal run's pose, crossing count or sanity.
    public static Vector3 PracticeStart(int target)
    {
        if(target>=8)
        {
            int bay=target==15?10:target+1;
            float x=bay==10?7.5f:bay==9?-4.2f:0;
            float z=bay==10?(target==15?3.4f:-14.6f):-7.8f;
            return new Vector3(EndlessHall.Stage.x+x,z,0);
        }
        if(target==7)return new Vector3(5.7f,-.65f,0);
        if(target==5||target==6)return new Vector3(31.6f,-9,90);
        if(target==3)return Starts[8];
        if(target==4)return Starts[10];
        if(target==1)return new Vector3(-8.4f,13.8f,0);
        if(target==2)return new Vector3(8.4f,-13.8f,180);
        return new Vector3(8.4f,19.8f,0);
    }
    int mapPage;
    int testSAN=100;
    bool keepDeck,keepDrank;
    float keepDeckTime;
    Vector3 keepHome;
    static readonly string[] dockNames={"01  初始停车场","02  地下车库","03  货架仓库","04  积水区","05  维修廊","06  泵站连廊","07  临时营地","08  转运闸门","叉车装卸位","备用物资间","检修配电柜","回程卷帘门","09  废弃停车区","10  装卸坡道","11  员工休息室","12  检修风道"};
    // x, local z, yaw. Real arrivals and the test selector share this catalogue.
    static readonly Vector3[] stops={
        P(0,-12.8f,0),P(-33,-11,0),P(33,-11,0),P(-33,16.6f,0),
        P(33,16.7f,0),P(-8,31,90),P(46.55f,35.3f,0),P(20,36,0),
        P(15,0,77),P(40.4f,37.4f,0),P(32,21,90),P(0,11.7f,0)
        ,P(-33,46,0),P(-14,54.5f,90),P(46.55f,53.6f,0),P(35.36f,61,90)
    };
    static Vector3 Spot(int ix)=>Yard+P(stops[ix].x,.04f,stops[ix].y);
    string District(){
        Vector3 pos=transform.position-Yard;
        if(pos.z>43){
            if(Refuge(pos))return L("08 交接区","Transfer");
            if(pos.x< -12)return L("09 废弃停车区","Long stay");
            if(pos.x<12)return L("10 半层装卸台","Dispatch");
            if(pos.x>39&&pos.z>56)return L("11 员工休息室","Canteen");
            if(pos.x>34&&pos.x<=39&&Mathf.Abs(pos.z-61)<1.8f)return L("12 检修风道","Duct");
            return L("北侧封库","North stores");
        }
        if(pos.z<15)return Mathf.Abs(pos.x)<11?L("停车层 01","Dock 01"):pos.x<0?L("地下车库","Parking"):L("货运仓库","Freight");
        if(pos.x< -11)return L("蓄水间","Sump");
        if(pos.x<11)return L("泵站连廊","Relay");
        if(pos.z>34&&pos.x>=43&&pos.x<50)return L("临时营地","Camp");
        return L("维修区","Service");
    }
    static readonly string[] homeTests={"红室门外","A 口 · 正向","B 口 · 反向","西翼 · 低顶","东翼 · 高厅","无限区入口","低理智 · 20","55 cm 窄缝","主厅","异常连测","切出 · 01","切出 · 02","切出 · 03","切出 · 04","切出 · 05","切出 · 06"};
    static int Family(int id)=>id>=20&&id<36?id-20:id>=8&&id<=14?id+1:id==15?10:-1;
    bool TrialPoint(int id,out Vector3 pose){
        int kind=Family(id);
        if(id>=40&&id<40+stops.Length){
            int at=id-40;var sp=Spot(at);pose=P(sp.x,sp.z,stops[at].z);return SafeStart(pose);
        }
        if(id==16){pose=Starts[2];return SafeStart(pose);}
        if(id>=60&&id<60+cuts.Length){
            var pos=ReturnPoint(id-60);pose=P(pos.x,pos.z,180);
            return SafeLanding(pos);
        }
        if(kind<0||kind>=9){
            pose=PracticeStart(kind<0?id:id==15?15:kind-1);
            if(SafeStart(pose))return true;
        }
        if(kind>=0){
            foreach(float dist in new[]{7.8f,6.8f,5f,3f,1f})
            foreach(int side in new[]{0,-1,1,-2,2,-3,3,-4,4}){
                pose=P(EndlessHall.Stage.x+side,-dist,0);
                if(SafeStart(pose))return true;
            }
        }
        pose=default;return false;
    }
    void BeginPractice(int target){BeginTest(target,-1);}
    void BeginTest(int target,int request){
        if(!gate.Unlocked||(!practice&&red.Inside)||Drinking)return;
        bool wantsDock=target>=40&&target<40+stops.Length;
        if(Application.isPlaying&&wantsDock!=inDepot){Send(Journey.Test,wantsDock,target,request);return;}
        bool closed=seal.activeSelf;
        seal.SetActive(false);body.enabled=false;
        var prev=stream;bool prevDeck=inDepot;
        int kind=Family(target);
        var trial=new EndlessHall(65438);
        if(kind>=0)trial.Exhibit(kind);
        stream=trial;inDepot=target>=40&&target<40+stops.Length;
        ShowSector();if(depot)depot.gameObject.SetActive(inDepot);Physics.SyncTransforms();
        if(!TrialPoint(target,out var pos)){
            stream=prev;inDepot=prevDeck;ShowSector();if(depot)depot.gameObject.SetActive(inDepot);
            seal.SetActive(closed);body.enabled=true;Physics.SyncTransforms();blocked=true;return;
        }
        if(!practice){
            bookmark=new Bookmark{position=transform.position,facing=transform.rotation,
                pitch=pitch,stride=stride,tapeTime=elapsed,route=path,sanity=sanity,sectors=prev,
                posture=motion,bodyHeight=body.height,recording=recording,torch=wantsTorch,stats=monitor,pin=pinSan};
            keepDeck=prevDeck;keepDrank=drank;keepHome=homePoint;keepDeckTime=clockDeck;
            restoreService=serviceOff;reserve=shift;
            if(kit!=null){originalNotes=kit.CopyNotes();kit.LoadNotes(null);}
        }
        shift=new ShiftState();rehearsing=false;blackout=0;
        practice=true;drank=false;fade=0;captionTime=0;
        homePoint=ReturnPoint(0);ServicePower(false);ShowWorld();
        var run=new Bookmark{position=P(pos.x,.045f,pos.y),facing=Quaternion.Euler(0,pos.z,0),
            sectors=trial,recording=target==15||target>=60,torch=target<=2,route=target==0?FoldPath.Doorway():new FoldPath()};
        run.sanity.Tick(inDepot?Sanity.Zone.Depot:Sanity.Region(pos.x,pos.y,false,false),0,false);
        run.sanity.SetPoints(target==6||target==15?20:testSAN);
        MoveObserver(run);blocked=false;
        if(target==15)echoes?.Begin(true);
    }
    void ReturnToRun(){
        if(!practice)return;
        if(Application.isPlaying&&keepDeck!=inDepot){Send(Journey.Back,keepDeck);return;}
        shift=reserve??new ShiftState();reserve=null;blackout=0;rehearsing=false;
        practice=false;captionTime=0;drank=keepDrank;homePoint=keepHome;inDepot=keepDeck;
        stream=bookmark.sectors;ServicePower(restoreService);ShowWorld();clockDeck=keepDeckTime;
        kit?.LoadNotes(originalNotes);originalNotes=null;
        MoveObserver(bookmark);bookmark=default;
    }

    Volume hallLight;
    VolumeProfile hallProfile;
    float hallLevel;

    void InstallHallLight()
    {
        hallLevel=Mathf.Clamp01(PlayerPrefs.GetFloat(Key+"hallLight",HallLight.DefaultLevel));
        // Never edit the shared eye or tape profile. This volume belongs to the player.
        hallProfile=ScriptableObject.CreateInstance<VolumeProfile>();
        HallLight.Configure(hallProfile);
        var go=new GameObject("Gallery / indirect fill");
        go.transform.SetParent(transform,false);
        go.layer=tape.gameObject.layer;
        hallLight=go.AddComponent<Volume>();
        hallLight.isGlobal=true;hallLight.priority=15;
        hallLight.sharedProfile=hallProfile;
        RefreshHallLight();
    }
    void RefreshHallLight()
    {
        hallLight.weight=inDepot?Mathf.Lerp(.86f,1f,hallLevel):HallLight.Weight(stream.Inside?0:transform.position.z,red.Inside,hallLevel);
    }

    void Awake()
    {
#if !UNITY_EDITOR
        SizeView();
#endif
        QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
        body=GetComponent<CharacterController>();
        inDepot=gameObject.scene.name==ReelTitle.Dock;
        if(inDepot){
            body.minMoveDistance=0;body.enabled=false;
            stream=new EndlessHall(65438);
        }else{
            ProbeGaps();InitStream();
            if(arriving==null&&(!HasCheckpoint||forceFresh))PickSpawn();
            whispers=Resources.Load<AudioClip>("RoomEN");
        }
        InstallHallLight();
        seal.SetActive(false);
        LampPower();
        voiceLevel=Mathf.Clamp01(PlayerPrefs.GetFloat(Key+"voices",.54f));
        hum=Mathf.Clamp01(PlayerPrefs.GetFloat(Key+"hum",.72f));
        gait=Mathf.Clamp01(PlayerPrefs.GetFloat(Key+"steps",.62f));
        sensitivity=Mathf.Clamp(PlayerPrefs.GetFloat(Key+"mouse",1.65f),.35f,3.6f);
        muted=false; // M is transient. Do not carry a legacy mute across launches.
        foot=gameObject.AddComponent<AudioSource>();foot.spatialBlend=0;foot.playOnAwake=false;
        foot.priority=32;foot.dopplerLevel=0;
        steps=Resources.LoadAll<AudioClip>("Foley");
        var start=transform.position;
        sanity.Tick(Sanity.Region(start.x,start.z,InUnlitBay(start),false),0,false);
        AudioSource FabricLayer(string clip)
        {
            var layer=gameObject.AddComponent<AudioSource>();
            layer.playOnAwake=false;layer.spatialBlend=0;layer.loop=true;layer.volume=0;
            layer.clip=Resources.Load<AudioClip>("L0Motion/"+clip);
            return layer;
        }
        fabric=FabricLayer("Cloth");breathing=FabricLayer("Breath");
        drone=Ballast(false);coil=Ballast(true);
        bed=Loop(drone);local=Loop(coil);
        if(!inDepot)echoes=new EchoDirector(this);
        MountKit();
        uiFont=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","SimHei"},22);
        chinese=uiFont && uiFont.HasCharacter('返');
        StartJourney();
        SetPause(false);
        var ticket=arriving;arriving=null;
        if(ticket!=null)Receive(ticket);else if(!LanPair.Active)ResumeEntry();
        if(!leaving)PairBegin();
    }

    void PickSpawn()
    {
        body.enabled=false;Physics.SyncTransforms();
        int last=PlayerPrefs.GetInt(Key+"start",-1);
        int pick=-1,count=0;
        for(int k=0;k<Starts.Length;k++)
            if(k!=last && SafeStart(Starts[k]) && UnityEngine.Random.Range(0,++count)==0)pick=k;
        if(pick<0 && last>=0 && last<Starts.Length && SafeStart(Starts[last]))pick=last;
        if(pick>=0)
        {
            var pos=Starts[pick];
            transform.SetPositionAndRotation(new Vector3(pos.x,.045f,pos.y),Quaternion.Euler(0,pos.z,0));
            PlayerPrefs.SetInt(Key+"start",pick);PlayerPrefs.Save();
        }
        body.enabled=true;
    }

    void CrossSeam()
    {
        if(motion.side||inDepot||red.Inside)return;
        Vector3 point=transform.position;
        if(stream.Cross(point,sanity.Points,out var socket))
        {
            body.enabled=false;
            ShowSector();
            transform.position=socket;body.enabled=true;
            Physics.SyncTransforms();
            RebaseView(socket-point);
            return;
        }
        if(stream.Inside)return;
        var next=path;
        float dz=next.Traverse(point.x,point.z);
        if(dz!=0)
        {
            var to=point+Vector3.forward*dz;
            // Same wall spacing and floor on both sides. Preserve horizontal and
            // vertical eye offsets, mouse pitch, walking direction and step phase.
            if(Physics.CheckCapsule(to+Vector3.up*.30f,to+Vector3.up*(body.height-.29f),.255f,~0,QueryTriggerInteraction.Ignore))return;
            body.enabled=false;transform.position=to;body.enabled=true;
            RebaseView(to-point);
            scanTimer=0;
        }
        path=next;
    }

    // Coherent mains hum underneath a second, spatially varying ballast voice.
    // Whole periods in eight seconds: no seam click or random pitch jumps.
    static AudioClip Ballast(bool nearby)
    {
        const int rate=24000;
        var data=new float[rate*8];
        for(int i=0;i<data.Length;i++)
        {
            double t=i*(Math.PI*2/rate);
            double y=nearby
                ? (.061*Math.Sin(t*100+.8)+.033*Math.Sin(t*200)+.015*Math.Sin(t*400+.3)+
                   .008*Math.Sin(t*700)+.003*Math.Sin(t*1100))*(.93+.07*Math.Sin(t*1.375))
                : .020*Math.Sin(t*50)+.040*Math.Sin(t*100)+.015*Math.Sin(t*199.875)+
                  .008*Math.Sin(t*300+.4)+.003*Math.Sin(t*599.75);
            data[i]=(float)y;
        }
        var clip=AudioClip.Create(nearby?"Fixture":"Service mains",data.Length,1,rate,false);
        clip.SetData(data,0);return clip;
    }

    AudioSource Loop(AudioClip clip)
    {
        var s=gameObject.AddComponent<AudioSource>();
        s.loop=true;s.playOnAwake=false;s.spatialBlend=0;s.clip=clip;s.volume=0;s.Play();return s;
    }

    void TraceBuzz(float dt)
    {
        scanTimer-=dt;
        if(scanTimer<=0)
        {
            scanTimer=.085f;
            Vector3 origin=eye.transform.position;
            float sum=0,side=0;
            foreach(var bulb in lights)
            {
                Vector3 d=bulb-origin;float d2=d.sqrMagnitude;
                if(d2>42.25f)continue;
                float w=Mathf.Max(0,1-d2/42.25f)*2.4f/(1.35f+d2);
                if(Physics.Linecast(origin,bulb,~0,QueryTriggerInteraction.Ignore))w*=.12f;
                sum+=w;side+=Vector3.Dot(transform.right,d.normalized)*w;
            }
            nearMix=Mathf.Clamp01(sum);pan=.69f*side/(sum+.055f);
        }
        float gain=muted?0:hum;
        float k=1-Mathf.Exp(-dt*7);
        if(!inDepot&&!red.Inside)gain*=1-.78f*hold-.16f*fieldStrength;
        float mains=red.Inside?.41f+red.Voices*.93f:(path.InSpur?.33f:.72f);
        if(inDepot)mains=.36f;
        bed.pitch=inDepot?.63f:1f+red.Chorus*.17f;
        if(silence>0&&!red.Inside&&!inDepot){float scale=silence>1.7f?Mathf.Lerp(1.59f,1,(silence-1.7f)/1.6f):0;gain*=scale;}
        bed.volume=Mathf.Lerp(bed.volume,Mathf.Min(.95f,gain*mains),k);
        local.volume=Mathf.Lerp(local.volume,gain*nearMix,k);
        local.panStereo=Mathf.Lerp(local.panStereo,pan,k);
    }

    void RedHallucinations(AudioSource s,float offset,float pitchFactor)
    {
        s.playOnAwake=false;s.loop=true;s.volume=0;s.spatialBlend=1;
        s.clip=whispers;s.pitch=pitchFactor;
        if(whispers){s.time=Mathf.Min(offset,whispers.length*.72f);s.Play();}
    }

    void LampPower()
    {
        torch.intensity=red.Candela*(toolMode==4?.12f:1f);
        torch.range=red.Reach;
        torch.enabled=wantsTorch && (!inDepot||shift.battery>0)&&!bagOpen&&red.Seconds<red.OutAt;
    }

    void StepRed(float dt)
    {
        var p=transform.position;
        if(red.Enter(path.InSpur,p.x,p.z))
        {
            seal.SetActive(true);
            Physics.SyncTransforms();
            EnterCrimson();
        }
        if(!red.Inside)return;
        bool wasBlind=red.Blind;
        float before=red.Seconds;
        red.Tick(dt,paused);RedPulse(before);
        if(!wasBlind)LampPower();
        if(red.Blind)
        {
            if(!wasBlind)
            {
                nearVoice.Stop();distantVoice.Stop();bed.Stop();local.Stop();foot.Stop();
                fabric.Stop();breathing.Stop();
                recording=false;tape.weight=0;monitor=false;
            }
            return;
        }
        // Independent offsets, slow stereo drift and a bounded total mix.
        float gain=muted?0:voiceLevel;
        nearVoice.volume=gain*.42f*red.Voices;
        distantVoice.volume=gain*.23f*red.Chorus;
        // Distance and panning now follow the two moving 3D sources.
    }

    bool InUnlitBay(Vector3 position)
    {
        // Use installed failed fixtures, not exposure, tape, or the handheld beam.
        foreach(var bulb in failed)
        {
            float dx=position.x-bulb.x,dz=position.z-bulb.z;
            if(dx*dx+dz*dz<=3.2f*3.2f &&
               !Physics.Linecast(eye.transform.position,bulb,~0,QueryTriggerInteraction.Ignore))return true;
        }
        return false;
    }
    void StepExposure(float dt)
    {
        if(!stream.Inside&&!inDepot)StepRed(dt);
        RefreshHallLight();
        Vector3 pos=transform.position;
        Sanity.Zone area=inDepot?Sanity.Zone.Depot:stream.Inside?stream.Region(pos,InUnlitBay(pos)):
            Sanity.Region(pos.x,pos.z,!red.Inside && InUnlitBay(pos),red.Inside);
        double prior=sanity.Points;
        if(red.Inside){
            // At the old fixed drain (80/min), even 100 SAN always expired at
            // 75 s. Synchronise the remaining points with the actual ending.
            sanity.Tick(area,0,paused);
            if(!paused&&dt>0){
                double left=Math.Max(0,red.EndAt-red.Seconds);
                sanity.SetPoints(sanity.Points*left/(left+dt));
            }
        }else sanity.Tick(area,Sheltered?0:inDepot&&shift.calm>0?dt*.32f:dt,paused);
        notice=Mathf.Max(0,notice-dt);
        if((prior>50 && sanity.Points<=50) || (prior>25 && sanity.Points<=25) ||
           (prior>10 && sanity.Points<=10))notice=5;
        if(Dead)
        {
            ClearApparition();
            // Invalidate on the lethal frame, before quit, camera fall or UI.
            DiscardEntry();
            if(nearVoice)nearVoice.Stop();
            if(distantVoice)distantVoice.Stop();
            if(redBoot){redBoot.Stop();redDrag.Stop();}
            bed.Stop();local.Stop();foot.Stop();fabric.Stop();breathing.Stop();
            if(bagOpen)BagView(false);
            monitor=false;recording=false;
            // Keep the lit scene under the tracking overlay. Don't cut to a stock hallway.
            if(red.Blind)torch.enabled=false;
            if(!red.Blind)BeginFall();
            AudioListener.pause=false;Cursor.visible=false;Cursor.lockState=CursorLockMode.Locked;
        }
    }

    string RegionTitle()
    {
        switch(sanity.Current)
        {
            case Sanity.Zone.Depot:return District();
            case Sanity.Zone.Damp:return L("潮湿地毯","Damp carpet");
            case Sanity.Zone.Unlit:return L("熄灯区","Unlit bay");
            case Sanity.Zone.Passage:return L("回环通道","Passage");
            case Sanity.Zone.Red:return L("红室","Red Rooms");
            default:return L("普通大厅","Gallery");
        }
    }
    void ShowSanity(float x,float y,float width,bool backing)
    {
        if(backing)Fill(x-18,y-12,width+36,87,new Color(.035f,.033f,.022f,.82f));
        var hue=sanity.Points<=25 ? new Color(1,.46f,.36f) : Amber;
        float part=Mathf.Clamp01((float)sanity.Points*.01f);
        string value=Math.Max(.1,Math.Round(sanity.Points,1)).ToString("0.0");
        TextAt(x,y,width,34,"SAN   "+value+" / 100",21,hue);
        TextAt(x,y,width,34,RegionTitle()+"   -"+Sanity.PerMinute(sanity.Current)+L(" / 分"," / min"),17,
               Color.white,TextAnchor.MiddleRight);
        Fill(x,y+46,width,5,new Color(.35f,.32f,.24f,.75f));
        if(part>0)Fill(x,y+46,width*part,5,hue);
    }

    // Fatigue, rather than energy, defaults to zero for existing level-entry saves.
    float Energy=>Mathf.Clamp(100-shift.fatigue,0,100);
    bool Pursued(){
        if(!inDepot||Dead)return false;
        foreach(var a in beasts)
            if(a!=null&&a.mode==Drive.Chase&&a.fadeLeft<=0&&a.rig.root.gameObject.activeInHierarchy&&(!LanPair.Linked||a.chasingPeer!=LanPair.Owner))return true;
        return false;
    }
    void Adrenaline(){shift.fatigue=shift.recovery=0;shift.winded=false;}
    void Exert(float dt,bool dash,bool jumped,bool moving){
        if(paused||Dead||dt<=0)return;
        if(Pursued()){Adrenaline();return;}
        if(dash||jumped){
            shift.fatigue=Mathf.Min(100,shift.fatigue+(dash?dt*10:0)+(jumped?12:0));
            if(shift.fatigue>=99.999f){shift.fatigue=100;shift.winded=true;}
            shift.recovery=1.5f;
        }else{
            float regain=Mathf.Max(0,dt-shift.recovery);
            shift.recovery=Mathf.Max(0,shift.recovery-dt);
            float metabolism=Mathf.Lerp(.5f,1f,Mathf.Clamp01(Food/25f));
            shift.fatigue=Mathf.Max(0,shift.fatigue-regain*(moving?7:15)*metabolism);
            if(Energy>=20)shift.winded=false;
        }
    }
    // Store the missing portion: a v2 checkpoint with no hunger field starts full.
    float Food=>Mathf.Clamp(100-shift.hunger,0,100);
    void TickHunger(float dt,bool sprint,bool moving){
        if(dt<=0||paused||Dead||red.Blind)return;
        shift.hunger=Mathf.Clamp(shift.hunger+dt*(sprint?.18f:moving?.10f:.06f),0,100);
    }
    static readonly string[] meterDigits=new string[101];
    void VitalPanel(){
        const float x=34,y=32;
        Wash(0,y-13,452,146,.76f);
        Fill(x,y+11,2,104,Thread);
        void Meter(int row,string key,float value,Color accent){
            float top=y+7+row*28;
            int n=Mathf.Clamp(row==3&&value>0?Mathf.Max(1,Mathf.RoundToInt(value)):Mathf.CeilToInt(value),0,100);
            if(value<25)accent=Color.Lerp(accent,new Color(1,.35f,.21f),.38f+.30f*Mathf.Sin(Time.unscaledTime*4));
            TextAt(x+14,top,58,28,key,15,Chalk);
            Fill(x+73,top+13,145,3,new Color(1,.97f,.9f,.17f));
            if(value>0)Fill(x+73,top+13,145*Mathf.Clamp01(value*.01f),3,accent);
            if(meterDigits[n]==null)meterDigits[n]=n.ToString();
            TextAt(x+229,top,43,28,meterDigits[n],15,value<25?accent:Chalk,TextAnchor.MiddleRight);
        }
        Meter(0,"SAN",(float)sanity.Points,Brass);
        Meter(1,"HP",shift.blood,new Color(.81f,.43f,.36f));
        Meter(2,"STA",Energy,new Color(.85f,.9f,.89f));
        Meter(3,L("饱食","FOOD"),Food,new Color(.68f,.74f,.56f));
    }
    const float DeadHold=2.16f;
    float deadClock;
    bool DeathTick(float dt){
        deadClock+=dt;
        return deadClock>=DeadHold;
    }
    void RestartLevel()
    {
        if(restarting || !Dead)return;
        if(pairRun&&inDepot){PairEnd("本次双人探索结束，请重新组队");return;}
        restarting=true;EndDropout();Save();AudioListener.pause=false;
        ReelTitle.Change(false);
    }

    Font endFont;
    RenderTexture tapeBuffer;
    Material vhs;
    AudioSource staticBurst;
    float gainBeforeFall=-1;
    void PrepareSignal(){
        endFont=Keep(Font.CreateDynamicFontFromOSFont(new[]{"Georgia","Times New Roman","Cambria"},116));
        vhs=Keep(new Material(Resources.Load<Shader>("DockWater")){name="SP / tracking"});
        if(vhs.FindPass("TAPEOUT")<0)throw new Exception("Signal pass missing");
        var hiss=Keep(AudioClip.Create("Tracking dropout",13440,1,24000,false));
        var samples=new float[hiss.samples];var rng=new System.Random(604);float delayed=0;
        for(int j=0;j<samples.Length;j++){
            float now=(float)rng.NextDouble()-.5f,t=j/24000f;
            float noise=(now-delayed)*.41f;delayed=now;
            samples[j]=noise*Mathf.Clamp01(t*48)*Mathf.Exp(-6.2f*t)*(.65f+.35f*Mathf.Sin(274*t));
        }
        hiss.SetData(samples,0);
        staticBurst=Channel("Tracking",1);staticBurst.spatialBlend=0;staticBurst.clip=hiss;
    }
    void EndDropout(){
        if(gainBeforeFall>=0){AudioListener.volume=gainBeforeFall;gainBeforeFall=-1;}
        if(staticBurst)staticBurst.Stop();
    }
    RenderTexture SignalOverlay(float seconds,int width,int height){
        // Only the transparent viewfinder is offscreen. No readback, copied scene or extra camera.
        float aspect=(float)width/Mathf.Max(height,1);
        int w=Mathf.Clamp(width,320,1920),h=Mathf.Clamp(Mathf.RoundToInt(w/Mathf.Max(.1f,aspect)),180,1440);
        if(!tapeBuffer)
            tapeBuffer=Keep(new RenderTexture(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){name="Signal / transparent OSD",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp});
        if(tapeBuffer.width!=w||tapeBuffer.height!=h){
            tapeBuffer.Release();tapeBuffer.width=w;tapeBuffer.height=h;
        }
        vhs.SetFloat("_Amount",aspect);
        vhs.SetFloat("_Seconds",seconds);
        var prev=RenderTexture.active;
        try{Graphics.Blit(Texture2D.whiteTexture,tapeBuffer,vhs,vhs.FindPass("TAPEOUT"));}
        finally{RenderTexture.active=prev;}
        return tapeBuffer;
    }
    void DeathScreen(float w,float h)
    {
        if(Event.current.type!=EventType.Repaint)return;
        if(fallTime>0&&fallTime<FallEnd){
            bool smile=assailant!=null&&assailant.kind==0;
            if(smile){
                float amount=h*.145f*Ease01(fallTime/.70f);
                Fill(0,0,w,amount,Color.black);Fill(0,h-amount,w,amount,Color.black);
            }
            float blink=.21f*Mathf.Exp(-fallTime*7)+.18f*Mathf.Exp(-Mathf.Abs(fallTime-(smile?1.18f:assailant==null?1.36f:.88f))*21);
            Fill(0,0,w,h,new Color(.16f,.014f,.009f,blink));
            Fill(0,0,w,h,new Color(0,0,0,.18f*Ease01((fallTime-1.43f)/.51f)));
            return;
        }
        float opacity=Ease01(deadClock/.27f);
        float jitter=(Mathf.PerlinNoise(Mathf.Floor(deadClock*29),.4f)-.5f)*(4+24*(1-opacity));
        var font=label.font;
        if(endFont)label.font=endFont;
        void Word(float dx,float dy,Color c){
            c.a*=opacity;
            TextAt(w*.5f-268+dx+jitter,h*.5f-99+dy,536,198,"Dead",116,c,TextAnchor.MiddleCenter);
        }
        Word(2,4,new Color(0,0,0,.86f));
        Word(-4,0,new Color(.39f,.01f,.015f,.63f));
        Word(2,-1,new Color(.95f,.02f,.02f,.44f));
        Word(0,0,new Color(1,.075f,.039f,1));
        label.font=font;
        if(vhs)GUI.DrawTexture(new Rect(0,0,w,h),SignalOverlay(deadClock,Screen.width,Screen.height),ScaleMode.StretchToFill,true);
        Fill(-1,-1,w+2,h+2,new Color(0,0,0,Ease01((deadClock-1.86f)/.30f)));
    }

    void Save()
    {
        PlayerPrefs.SetFloat(Key+"hallLight",hallLevel);
        PlayerPrefs.SetFloat(Key+"voices",voiceLevel);
        PlayerPrefs.SetFloat(Key+"hum",hum);PlayerPrefs.SetFloat(Key+"steps",gait);
        PlayerPrefs.SetFloat(Key+"mouse",sensitivity);
        PlayerPrefs.Save();
    }

    void SetSessionMute(bool silent)
    {
        muted=silent;CrimsonMute(silent);
        // Stop ringing one-shots immediately, without overriding any user slider.
        foreach(var source in GetComponentsInChildren<AudioSource>(true))source.mute=silent;
        if(foot)foot.mute=silent;
        if(rail)rail.mute=silent;
        if(echoFoot)echoFoot.mute=silent;
        if(dripEmitter)dripEmitter.mute=silent;
        if(leak)leak.mute=silent;
        foreach(var a in plantSounds)if(a)a.mute=silent;
        foreach(var a in sounds)if(a)a.mute=silent;
        foreach(var a in beasts)if(a!=null)a.throat.mute=silent;
        if(echoTail)echoTail.mute=silent;
        if(recorder)recorder.mute=silent;
    }
    void SetPause(bool open)
    {
        if(open){EndTools();hold=scuff=0;forwardIntent=rushing=false;}
        if(paused && !open)Save();
        paused=open;AudioListener.pause=paused;
        SetPointer(open||bagOpen);
    }
    void OnApplicationFocus(bool focused)
    {
        if(!focused && body && !Dead&&!leaving&&drop<=0&&land<=0){ResetConsole();SetPause(true);}
    }
    void OnDisable(){EndDropout();ResetConsole();AudioListener.pause=false;Cursor.lockState=CursorLockMode.None;Cursor.visible=true;}
    void OnDestroy()
    {
        DisposeJourney();
        kit?.Release();kit=null;
        if(Application.isPlaying)echoes?.Dispose();
        if(hallProfile)
        {
            foreach(var component in hallProfile.components)if(component)Destroy(component);
            Destroy(hallProfile);
        }
        if(drone)Destroy(drone);if(coil)Destroy(coil);if(uiFont)Destroy(uiFont);
    }
    void OnApplicationQuit(){if(body)Save();}
    void Update()
    {
        if(PairFrame())return;
        if(CutFrame())return;
        if(!Dead&&Input.GetKeyDown(KeyCode.F2))ToggleView();
        if(Dead)
        {
            if(fallTime>0&&fallTime<FallEnd){
                FallTick(Mathf.Min(.06f,Time.unscaledDeltaTime));
                if(fallTime<.62f||!Input.GetKeyDown(KeyCode.Space))return;
                FallTick(FallEnd);return;
            }
            if(gainBeforeFall<0){
                gainBeforeFall=AudioListener.volume;
                if(staticBurst&&!muted&&Application.isPlaying){staticBurst.volume=.5f*voiceLevel;staticBurst.Play();}
            }
            AudioListener.volume=gainBeforeFall*(1-Ease01(deadClock/.68f));
            if(DeathTick(Mathf.Min(.1f,Time.unscaledDeltaTime))||Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter))RestartLevel();
            return;
        }
        if(!paused&&(toolMode>=0||wrapping>0)&&(Input.GetKeyDown(KeyCode.Escape)||Input.GetMouseButtonDown(1)||Input.GetKeyDown(KeyCode.B))){
            EndTools();return;
        }
        if(bagOpen&&(Input.GetKeyDown(KeyCode.Escape)||Input.GetKeyDown(KeyCode.F8))){BagView(false);return;}
        if(HandleOverlay()){
            if(pairRun&&paused&&inDepot){NightTick(Mathf.Min(.06f,Time.deltaTime));if(Dead)SetPause(false);}
            return;
        }
        if(red.Blind){StepExposure(Time.deltaTime);echoes?.Tick(0);return;}
        PackControls(Mathf.Min(.06f,Time.deltaTime));
        if(Input.GetKeyDown(KeyCode.Tab)){pinSan=!pinSan;notice=0;}
        float dt=Mathf.Min(.06f,Time.deltaTime);
        if(Input.GetKeyDown(KeyCode.F1)){monitor=!monitor;samples=0;seconds=fps=0;}
        if(monitor)
        {
            seconds+=Time.unscaledDeltaTime;samples++;
            if(seconds>=.45f){fps=samples/seconds;samples=0;seconds=0;}
        }
        if(!bagOpen&&Input.GetKeyDown(KeyCode.V))
        {
            recording=!recording;tape.weight=recording?1:0;elapsed=0;
        }
        if(recording)elapsed+=Time.unscaledDeltaTime;
        if(Input.GetKeyDown(KeyCode.M))SetSessionMute(!muted);
        if(!bagOpen&&Input.GetKeyDown(KeyCode.F)){
            wantsTorch=!wantsTorch;
            if(inDepot&&shift.battery<=0){wantsTorch=false;Toast(L("电量不足  /  R 换电池","Battery empty / R"));}
            LampPower();
        }
        var move=new Vector3((Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0),0,
                             (Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0));
        bool running=AdvanceBody(dt,Drinking||bagOpen?Vector3.zero:move,Input.GetKey(KeyCode.LeftShift),
            Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl),
            !bagOpen&&!packBlock&&!Drinking&&Input.GetKeyDown(KeyCode.Space),!bagOpen&&!packBlock&&!HandsBusy&&Input.GetKey(KeyCode.E),
            bagOpen||packBlock?0:Input.GetAxisRaw("Mouse X")*sensitivity,bagOpen||packBlock?0:Input.GetAxisRaw("Mouse Y")*sensitivity);
        TickHunger(dt,running,travelSpeed>.1f);
        StepExposure(Time.deltaTime);
        echoes?.Tick(dt);
        if(Dead || red.Blind){EndTools();GatePower(false);if(Drinking)ResetBottle();return;}
        TickJourney(dt,!bagOpen&&!packBlock&&!HandsBusy&&Input.GetKey(KeyCode.E));
        if(Dead){EndTools();GatePower(false);return;}
        bool occupied=HandsBusy;
        FieldTick(dt);
        FitKit(dt,!occupied&&!bagOpen&&!packBlock&&!usingSeam&&Input.GetKeyDown(KeyCode.E));
        packBlock=false;
        TraceBuzz(dt);
        if(motion.ground&&!motion.side&&(landed||stride>=(running?.95f:body.height<1.65f?.59f:.77f)))
        {
            stride=0;
            clothSnap=landed?1:running?.86f:.39f;
            if(red.Inside)CrimsonStep();else ShadowFootfall(running);
            if(inDepot){
                SecondStep();
                bool splash=OnPuddle(transform.position);
                if(splash)WaterStep(transform.position);
                Announce(transform.position,(running?13:body.height<1.65f?2.2f:6.8f)+(splash?3:0));
            }
            if(!muted && (inDepot||steps.Length>0))
            {
                Vector3 p=transform.position;
                bool wet=red.Inside?RedWet(p):inDepot?OnPuddle(p):stream.Inside?stream.Wet(p):Sanity.WetCarpet(p.x,p.z);
                AudioClip strike;
                if(inDepot||red.Inside){
                    strike=Sole(wet);
                    foot.pitch=(float)(.975+bootNoise.NextDouble()*.05);
                    // Ripple timing is independent from the sound setting.
                }else{
                    int index=UnityEngine.Random.Range(0,steps.Length);
                    if(index==lastStep && steps.Length>1)index=(index+1)%steps.Length;
                    lastStep=index;
                    foot.pitch=UnityEngine.Random.Range(.92f,1.04f)*(wet?.86f:1f);
                    strike=steps[index];
                }
                float strength=inDepot?(landed?.73f:running?.62f:body.height<1.65f?.24f:.48f):
                    (landed?.54f:running?.50f:body.height<1.65f?.18f:.34f)*(wet?.82f:1f);
                foot.PlayOneShot(strike,gait*strength);Rebound(strike,running);BorrowStep(strike);
            }
        }
    }

    string L(string cn,string en)=>chinese?cn:en;
    void TextAt(float x,float y,float w,float h,string text,int size,Color color,TextAnchor align=TextAnchor.MiddleLeft)
    {
        label.fontSize=size;label.alignment=align;label.normal.textColor=color;
        GUI.Label(new Rect(x,y,w,h),text,label);
    }
    static void Fill(float x,float y,float w,float h,Color c)
    {
        var tint=GUI.color;GUI.color=c;GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);GUI.color=tint;
    }
    float Slider(float y,string title,float value,float min,float max)
    {
        TextAt(48,y,200,40,title,21,Color.white);
        float v=GUI.HorizontalSlider(new Rect(226,y+13,243,25),value,min,max);
        TextAt(470,y,68,40,max==1?Mathf.RoundToInt(v*100)+"%":v.ToString("0.00"),19,Amber,TextAnchor.MiddleRight);
        return v;
    }
    void CommandPanel(float w,float h)
    {
        Fill(0,0,w,h,new Color(.018f,.015f,.01f,.60f));
        GUI.BeginGroup(new Rect((w-590)/2,(h-370)/2,590,370));
        Fill(0,0,590,370,new Color(.055f,.051f,.036f,.97f));Fill(0,0,590,4,Amber);
        TextAt(42,30,500,30,gate.Waiting?"LEVEL 0     /     02":"LEVEL 0     /     01",17,Amber);
        TextAt(42,67,500,52,gate.Waiting?L("输入确认码","Enter code"):L("输入指令","Enter command"),30,Color.white);
        Fill(44,136,502,58,new Color(.02f,.02f,.015f,.98f));
        string value=gate.Waiting?new string('*',line.Length):line;
        TextAt(58,139,473,50,value+(((int)(Time.unscaledTime*2)&1)==0?"_":""),23,Amber);
        TextAt(42,202,520,45,retry?L("输入有误，请从指令重新开始。","Try again from the command."):
            L("请使用英文输入法。回车提交，Esc 取消。","Use English input. Enter to submit, Esc to cancel."),17,Color.white);
        bool submit=GUI.Button(new Rect(44,269,295,58),L("提交    Enter","Submit    Enter"),button);
        bool close=GUI.Button(new Rect(357,269,189,58),L("取消    Esc","Cancel    Esc"),button);
        GUI.EndGroup();
        if(submit)ConfirmCommand();else if(close)Dismiss();
    }
    void PracticeMenu(float w,float h){
        if(!gate.Unlocked){ResetConsole();return;}
        Fill(0,0,w,h,new Color(.015f,.017f,.021f,.67f));
        GUI.BeginGroup(new Rect((w-964)/2,(h-812)/2,964,812));
        Fill(0,0,964,812,new Color(.057f,.052f,.046f,.98f));Fill(0,0,964,4,Amber);
        TextAt(44,28,500,36,"FIELD TEST    /    F8",18,Amber);
        TextAt(44,67,800,46,L("区域传送","Travel catalogue"),32,Color.white);
        bool locked=red.Inside&&!practice||Drinking;
        TextAt(44,121,895,35,locked?L("请先离开红室或完成喝水动作。","Unavailable now"):blocked?L("落点被占用，未移动。","Blocked"):
            L("退出测试可返回原探索；死亡将重新从 Level 0 开始。","Exit to restore your run. Death restarts Level 0."),17,Color.white);
        for(int i=0;i<3;i++){
            float x=44+295*i;
            if(GUI.Button(new Rect(x,177,282,52),i==0?L("大厅与切出点","Entry points"):i==1?L("无限区  /  16","Bays  /  16"):"LEVEL 1   /   16",button))mapPage=i;
            if(mapPage==i)Fill(x,230,282,3,Amber);
        }
        int request=-1;bool enabled=GUI.enabled;GUI.enabled=enabled&&!locked;
        int count=mapPage==2?dockNames.Length:16;
        for(int k=0;k<count;k++){
            int id=mapPage==2?40+k:mapPage==1?20+k:k<8?k:k==8?16:k==9?15:60+k-10;
            string title=mapPage==2?dockNames[k]:mapPage==1?EndlessHall.Names[k]:homeTests[k];
            if(GUI.Button(new Rect(44+(k%4)*221,252+k/4*(mapPage==2?53:70),208,mapPage==2?48:58),L(title,(mapPage==2?"Dock ":mapPage==1?"Bay ":"Point ")+(k+1)),button))request=id;
        }
        TextAt(44,544,150,45,"SAN   "+testSAN,20,Amber);
        testSAN=Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(188,561,260,24),testSAN,1,100));
        if(GUI.Button(new Rect(479,539,210,53),L("坐标  "+(coordinates?"开":"关"),"Coordinates"),button))coordinates=!coordinates;
        if(GUI.Button(new Rect(703,539,211,53),L("断电演练","Blackout"),button))request=143;
        if(mapPage==2){
            for(int j=0;j<4;j++){
                string name=j==0?L("补给试用","Supplies"):j==1?L("笑魇","Veil"):j==2?L("猎犬","Hound"):L("窃皮者","Molt");
                if(inDepot&&j>0&&!available[j-1])name+=" · "+slotNotice[j-1];
                if(GUI.Button(new Rect(44+j*221,468,208,47),name,button))request=160+j;
            }
        }
        GUI.enabled=enabled;
        bool resume=GUI.Button(new Rect(44,723,425,55),L("继续  /  Esc","Resume"),button);
        GUI.enabled=enabled&&practice;
        bool back=GUI.Button(new Rect(488,723,425,55),L("退出测试，返回原探索","Restore run"),button);
        GUI.enabled=enabled;
        TextAt(44,624,870,65,L("按 V 查看切出位置。长按 E 穿墙，轻按 E 操作物品。\n断电演练仅在测试中持续 19 秒，F 键仍可开关手电。","Use V to see seams. Hold E to cross. Tap E to interact. Blackout drill: 19s."),17,Amber);
        GUI.EndGroup();
        if(request>=0){
            BeginTest(request==143?43:request>=160?40:request,request);
            if(!leaving)AfterTest(request);
        }else if(back)ReturnToRun();
        else if(resume){ResetConsole();SetPause(false);}
    }
    void PracticeInfo(float w,float h)
    {
        if(coordinates || practice&&stream.Inside)
        {
            var p=transform.position;
            string route=path.InSpur?L("红室支路","RED SPUR"):L("正向 ","A ")+path.Passes+"/3"+
                (path.VisitCenter?L("  ·  请经过大厅中部","  /  center next"):"");
            if(inDepot)route=L("高度  ","Height  ")+p.y.ToString("0.00")+" m  /  "+(OnPuddle(p)?L("涉水","Water"):District());
            else if(stream.Inside)route=L("变化 ","Changes ")+stream.Changes+"/"+stream.Rolls+
                "   "+stream.Chances(sanity.Points)+"%"+(stream.Changed?L("  ·  身后已变","  /  changed"):"");
            Fill(32,200,423,86,new Color(.025f,.02f,.012f,.79f));
            TextAt(49,206,395,34,stream.Inside?$"{stream.Cell}    "+L(EndlessHall.Names[stream.Kind],"Sector "+stream.Kind):$"X {p.x:0.0}    Z {p.z:0.0}    {transform.eulerAngles.y:000}°",19,Color.white);
            TextAt(49,243,395,34,route,18,Amber);
        }
        if(!practice || red.Seconds>5)return;
        string hint=inDepot?District()+L("  ·  F8 选择区域"," / F8"):stream.Inside?L("无限区  ·  进房后再折返，观察变化","Endless / Enter a bay, then backtrack"):
            transform.position.x>31&&transform.position.z< -4?L("穿过矮门，左转再右转","Go through, turn left then right"):
            red.Inside?L("红室测试  ·  入口已封闭","Red Rooms  /  sealed"):
            path.InSpur && transform.position.z>19.2f?L("红室测试  ·  按 W 直走穿过入口","Red Rooms  /  Walk forward with W"):
            transform.position.x < -15f?L("西翼  ·  低顶回廊","West  /  Low halls"):
            transform.position.x > 15f?L("东翼  ·  高顶柱厅","East  /  Colonnade"):
            L("探索测试  ·  F8 打开菜单","Explore  /  F8");
        if(stream.Inside&&stream.Kind>=9)
        {
            switch(stream.Kind)
            {
                case 12:hint=L("矮门内侧  ·  按住 Ctrl 穿过","Hold Ctrl under the lintel");break;
                case 13:hint=L("高槛  ·  靠近后向前跳","Step up and jump forward");break;
                case 14:hint=L("夹缝  ·  长按 E，松开退回","Hold E / Release to back out");break;
                default:hint=L(EndlessHall.Names[stream.Kind]+"  ·  F8 选择区域","Next area via F8");break;
            }
        }
        if(echoes!=null&&echoes.Caption!=null)hint=echoes.Caption;
        if(blackout>0)hint=L("断电演练  ·  ","Blackout / ")+Mathf.CeilToInt(blackout)+" s";
        Fill((w-554)/2,40,554,81,new Color(.025f,.02f,.012f,.82f));
        TextAt((w-540)/2,47,540,36,hint,21,Amber,TextAnchor.MiddleCenter);
        TextAt((w-540)/2,81,540,32,L("Esc 可返回原探索","Esc to return to your run"),16,Color.white,TextAnchor.MiddleCenter);
    }


    // Canary | local view and field details. The CharacterController remains the only
    // physical body. Mesh and material instances are owned for one run, not one tile.
    FieldKit kit;
    float travelSpeed;
    void MountKit()
    {
        if(kit!=null)return;
        var file=Resources.Load<TextAsset>("CanaryKit/Yellow");
        if(!file){Debug.LogError("CanaryKit/Yellow is missing");return;}
        kit=new FieldKit(this,file);
        kit.Dress();
    }
    void FitKit(float dt,bool interact)
    {
        if(kit==null||paused||Dead||red.Blind||dt<=0)return;
        kit.Tick(dt,interact);Bounce(dt);
    }
    sealed class FieldKit
    {
        readonly HdrpWalk p;
        bool lampStowed;
        readonly List<UnityEngine.Object> made=new List<UnityEngine.Object>();
        readonly List<GameObject> roots=new List<GameObject>();
        readonly Transform[] joint=new Transform[15];
        readonly Dictionary<PrimitiveType,Mesh> primitives=new Dictionary<PrimitiveType,Mesh>();
        readonly RaycastHit[] hits=new RaycastHit[16];
        readonly Transform rig,right,left,glove,fixture,belt,clue;
        readonly Transform[] trims=new Transform[6];
        readonly SkinnedMeshRenderer skin;
        readonly Mesh cloth;
        Mesh sleeve;
        readonly Material latex,edge,metal,ochre,ivory,beacon,canvas,glass;
        int[] whole,first;
        Vector3[] rest;
        float time,phase,pace,run,raise,film,dip,reach,effort,hint,settle;
        bool reaching;
        int note;
        Vector2Int stamp;
        bool home;
        readonly bool[] taken=new bool[96];
        int slot;
        Vector3 torchOrigin;
        Quaternion torchAxis;
        T Own<T>(T asset) where T:UnityEngine.Object
        {
            asset.hideFlags=HideFlags.DontSave; made.Add(asset);return asset;
        }
        static Transform Node(Transform parent,string name)
        {
            var x=new GameObject(name).transform;
            x.SetParent(parent,false);return x;
        }
        Transform Root(Transform parent,string name)
        {
            var x=Node(parent,name);roots.Add(x.gameObject);return x;
        }
        static void Drop(UnityEngine.Object a)
        {
            if(!a)return;
            if(Application.isPlaying)UnityEngine.Object.Destroy(a);
            else UnityEngine.Object.DestroyImmediate(a);
        }
        public void Release()
        {
            if(p.torch){p.torch.transform.localPosition=torchOrigin;p.torch.transform.localRotation=torchAxis;}
            foreach(var g in roots)Drop(g);
            foreach(var a in made)Drop(a);
        }
        static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
        static Vector3 Vector(System.IO.BinaryReader f)=>V(f.ReadSingle(),f.ReadSingle(),f.ReadSingle());
        static int[] Faces(System.IO.BinaryReader f)
        {
            int n=f.ReadInt32();var faces=new int[n];
            System.Buffer.BlockCopy(f.ReadBytes(n*4),0,faces,0,n*4);
            return faces;
        }
        void Bind(int id,string name,int parent,Vector3 where)
        {
            var j=Node(parent<0?rig:joint[parent],name);
            j.position=rig.TransformPoint(where);joint[id]=j;
        }
        Texture2D LoadMap(System.IO.BinaryReader f,bool normal)
        {
            var tex=Own(new Texture2D(2,2,TextureFormat.RGBA32,true,normal));
            if(!tex.LoadImage(f.ReadBytes(f.ReadInt32()),true))throw new System.IO.InvalidDataException("Canary surface");
            tex.anisoLevel=6;tex.filterMode=FilterMode.Trilinear;return tex;
        }
        void Load(TextAsset data)
        {
            using var file=new System.IO.MemoryStream(data.bytes,false);
            using var f=new System.IO.BinaryReader(file);
            if(f.ReadInt32()!=0x34544b43)throw new System.IO.InvalidDataException("Canary version");
            Bind(0,"Pelvis",-1,V(0,.86f,0)); Bind(1,"Spine",0,V(0,1.015f,0)); Bind(2,"Hood",1,V(0,1.455f,0));
            for(int i=0;i<2;i++)
            {
                float s=i==0?-1:1;string side=i==0?"L.":"R.";int k=3+i*3;
                Bind(k,side+"Thigh",0,V(.121f*s,.86f,0));
                Bind(k+1,side+"Shin",k,V(.14f*s,.475f,0));
                Bind(k+2,side+"Boot",k+1,V(.144f*s,.09f,0));
                k+=6;
                Bind(k,side+"Arm",1,V(.194f*s,1.36f,0));
                Bind(k+1,side+"Elbow",k,V(.285f*s,1.132f,0));
                Bind(k+2,side+"Glove",k+1,V(.327f*s,.916f,.056f));
            }
            int count=f.ReadInt32();
            var a=new Vector3[count];var n=new Vector3[count];var u=new Vector2[count];
            var w=new BoneWeight[count];var bind=new Matrix4x4[joint.Length];
            for(int i=0;i<bind.Length;i++)bind[i]=joint[i].worldToLocalMatrix*rig.localToWorldMatrix;
            for(int i=0;i<count;i++)
            {
                a[i]=Vector(f);n[i]=Vector(f);u[i]=new Vector2(f.ReadSingle(),f.ReadSingle());
                int l=f.ReadByte(),r=f.ReadByte();float t=f.ReadSingle();
                w[i]=t<=.5f?new BoneWeight{boneIndex0=l,boneIndex1=r,weight0=1-t,weight1=t}:
                    new BoneWeight{boneIndex0=r,boneIndex1=l,weight0=t,weight1=1-t};
            }
            whole=Faces(f);first=Faces(f);
            rest=a;cloth.vertices=a;cloth.normals=n;cloth.uv=u;cloth.triangles=whole;
            cloth.boneWeights=w;cloth.bindposes=bind;cloth.RecalculateTangents();
            skin.sharedMesh=cloth;skin.rootBone=joint[0];skin.bones=joint;
            skin.sharedMaterial=canvas;skin.localBounds=new Bounds(Vector3.zero,V(2.3f,3,2.5f));
            skin.shadowCastingMode=ShadowCastingMode.Off;skin.updateWhenOffscreen=true;
            SetFirstPerson(true);
            count=f.ReadInt32();a=new Vector3[count];u=new Vector2[count];
            for(int i=0;i<count;i++){a[i]=Vector(f);u[i]=new Vector2(f.ReadSingle(),f.ReadSingle());}
            sleeve=Own(new Mesh{name="Sealed yellow sleeve"});
            sleeve.vertices=a;sleeve.uv=u;sleeve.triangles=Faces(f);
            sleeve.RecalculateNormals();sleeve.RecalculateTangents();
            canvas.SetTexture("_BaseColorMap",LoadMap(f,false));
            canvas.SetTexture("_NormalMap",LoadMap(f,true));
            canvas.SetFloat("_NormalScale",.57f);
            canvas.EnableKeyword("_NORMALMAP");canvas.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
        }
        public void SetFirstPerson(bool local)
        {
            // Keep the rim of the first-person chest behind even a nearly vertical
            // view. Leave the world-space collision point where the boots land.
            var pose=rest;
            if(local)
            {
                pose=(Vector3[])rest.Clone();
                for(int i=0;i<pose.Length;i++)
                {
                    float y=pose[i].y;
                    pose[i].z+=.236f*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.08f,.86f,y)));
                    float waist=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.67f,.99f,y));
                    pose[i].x*=1-.135f*waist;
                    pose[i].z*=1-.28f*waist;
                    pose[i].z-=.105f*waist+.125f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.01f,1.28f,y));
                    if(y>.24f&&y<.78f){
                        float crease=.0054f*Mathf.Sin(88*y+27*pose[i].x)*Mathf.Sin(y*17.1f);
                        pose[i].z+=crease*Mathf.Clamp(pose[i].z*9,-1,1);
                    }
                }
            }
            cloth.vertices=pose;cloth.triangles=local?first:whole;cloth.RecalculateBounds();
            skin.shadowCastingMode=local?ShadowCastingMode.Off:ShadowCastingMode.On;
        }
        // Full third-person kit with the original rest positions and triangles.
        // Never touch the first-person cut mesh or reparent a player's bones.
        public SkinnedMeshRenderer BorrowSuit(Transform carrier,out Transform[] copy){
            var shell=Node(carrier,"Borrowed / Canary");
            copy=new Transform[joint.Length];
            for(int i=0;i<joint.Length;i++){
                int parent=Array.IndexOf(joint,joint[i].parent);
                var j=Node(parent<0?shell:copy[parent],joint[i].name);
                j.localPosition=i==0?V(0,.86f,0):joint[i].localPosition;
                copy[i]=j;
            }
            var mesh=Own(UnityEngine.Object.Instantiate(cloth));
            mesh.name="Canary / double";
            mesh.vertices=rest;mesh.triangles=whole;mesh.RecalculateBounds();mesh.RecalculateTangents();
            var suit=shell.gameObject.AddComponent<SkinnedMeshRenderer>();
            suit.sharedMesh=mesh;suit.rootBone=copy[0];suit.bones=copy;suit.sharedMaterial=canvas;
            suit.localBounds=new Bounds(Vector3.zero,V(2.6f,3.2f,2.6f));
            suit.shadowCastingMode=ShadowCastingMode.On;suit.updateWhenOffscreen=true;
            return suit;
        }
        // Assembly finishes are merged once per rigid part. No primitive collider
        // is attached to either hand or to the wall dressing.
        readonly Dictionary<Material,List<CombineInstance>> pieces=new Dictionary<Material,List<CombineInstance>>();
        Mesh Primitive(PrimitiveType kind)
        {
            if(primitives.TryGetValue(kind,out var m))return m;
            var temp=GameObject.CreatePrimitive(kind);temp.SetActive(false);
            primitives[kind]=m=temp.GetComponent<MeshFilter>().sharedMesh;Drop(temp);return m;
        }
        void Add(Mesh mesh,Material mat,Vector3 pos,Vector3 size,Quaternion q)
        {
            if(!pieces.TryGetValue(mat,out var list))pieces[mat]=list=new List<CombineInstance>();
            list.Add(new CombineInstance{mesh=mesh,transform=Matrix4x4.TRS(pos,q,size)});
        }
        void Box(Material mat,Vector3 at,Vector3 scale,float z=0)
            =>Add(Primitive(PrimitiveType.Cube),mat,at,scale,Quaternion.Euler(0,0,z));
        void Oval(Material mat,Vector3 at,Vector3 scale,float z=0)
            =>Add(Primitive(PrimitiveType.Sphere),mat,at,scale,Quaternion.Euler(0,0,z));
        void Tube(Material mat,Vector3 at,float radius,float length)
            =>Add(Primitive(PrimitiveType.Cylinder),mat,at,V(2*radius,.5f*length,2*radius),Quaternion.Euler(90,0,0));
        void Finish(Transform at)
        {
            foreach(var pair in pieces)
            {
                var m=Own(new Mesh{name=at.name+" / "+pair.Key.name});
                m.CombineMeshes(pair.Value.ToArray(),true,true);
                var sub=Node(at,pair.Key.name);
                sub.gameObject.AddComponent<MeshFilter>().sharedMesh=m;
                var r=sub.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterial=pair.Key;r.shadowCastingMode=ShadowCastingMode.Off;
            }
            pieces.Clear();
        }
        // KIT2: one indexed mesh per device/finish. Metres, Y up, grip at zero.
        // Studio, cameras and modifiers stay in the two editable Blender files.
        void LoadDevices(Material[] palette)
        {
            var data=Resources.Load<TextAsset>("FieldDevices");
            if(!data)throw new System.IO.FileNotFoundException("FieldDevices.bytes");
            using var f=new System.IO.BinaryReader(new System.IO.MemoryStream(data.bytes,false));
            if(f.ReadUInt32()!=0x3254494b)throw new System.IO.InvalidDataException("KIT2 signature");
            int count=f.ReadInt32(),seen=0;
            if(count<2||count>palette.Length*2)throw new System.IO.InvalidDataException("KIT2 parts");
            for(int i=0;i<count;i++)
            {
                int device=f.ReadInt32(),slot=f.ReadInt32(),n=f.ReadInt32();
                if((uint)device>1||(uint)slot>=palette.Length||n<3||n>65535)
                    throw new System.IO.InvalidDataException("KIT2 header");
                var vertices=new Vector3[n];var normals=new Vector3[n];
                for(int j=0;j<n;j++){vertices[j]=Vector(f);normals[j]=Vector(f);}
                int size=f.ReadInt32();
                if(size<3||size>240000||size%3!=0)throw new System.IO.InvalidDataException("KIT2 triangles");
                var faces=new int[size];
                for(int j=0;j<size;j++)
                {
                    faces[j]=f.ReadUInt16();
                    if(faces[j]>=n)throw new System.IO.InvalidDataException("KIT2 index");
                }
                if(device==0&&slot==8)continue; // LCD silk is replaced by the actual view.
                var label="Blender / "+(device==0?"VX-8 / ":"N06 / ")+palette[slot].name;
                var mesh=Own(new Mesh{name=label,vertices=vertices,normals=normals,triangles=faces});
                var part=Node(device==0?left:right,label);
                part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=part.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=palette[slot];renderer.shadowCastingMode=ShadowCastingMode.Off;
                if(device==0&&slot==10){
                    var uv=new Vector2[n];
                    for(int j=0;j<n;j++)uv[j]=new Vector2(.5f+(vertices[j].x+.009f)/.0448f,.5f+(vertices[j].y-.056f)/.0295f);
                    mesh.uv=uv;
                    p.liveFinder=p.Film("Live finder",3,3020);renderer.sharedMaterial=p.liveFinder;
                }
                seen|=1<<device;
            }
            if(seen!=3||f.BaseStream.Position!=f.BaseStream.Length)
                throw new System.IO.InvalidDataException("KIT2 incomplete");
        }
        void Props()
        {
            p.FitPattern(right,0);p.FitPattern(left,1);p.FitPattern(glove,2);
            p.FitPattern(joint[5],8);p.FitPattern(joint[8],8);
            for(int i=0;i<36;i++)
            {
                float a=i*10*Mathf.Deg2Rad;
                Add(Primitive(PrimitiveType.Cube),latex,V(.219f*Mathf.Sin(a),0,.201f*Mathf.Cos(a)),
                    V(.04f,.054f,.013f),Quaternion.Euler(0,i*10,0));
            }
            Box(edge,V(0,0,.209f),V(.085f,.056f,.016f));
            Box(metal,V(0,.002f,.219f),V(.06f,.036f,.006f));
            Box(ochre,V(.012f,.002f,.223f),V(.009f,.024f,.003f));
            Box(latex,V(.166f,-.029f,.14f),V(.09f,.119f,.074f));
            Box(edge,V(.166f,.002f,.178f),V(.095f,.053f,.008f));
            Box(metal,V(.166f,-.01f,.184f),V(.018f,.021f,.004f));
            Finish(belt);
        }

        public FieldKit(HdrpWalk owner,TextAsset data)
        {
            p=owner;torchOrigin=p.torch.transform.localPosition;torchAxis=p.torch.transform.localRotation;
            var template=p.Surface;
            Material Mat(string name,float r,float g,float b,float smooth,float metallic=0)
            {
                var m=Own(new Material(template){name=name});
                m.SetTexture("_BaseColorMap",Texture2D.whiteTexture);
                m.SetTextureScale("_BaseColorMap",Vector2.one);m.SetTextureOffset("_BaseColorMap",Vector2.zero);
                m.SetColor("_BaseColor",new Color(r,g,b));m.SetColor("_EmissiveColor",Color.black);
                m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metallic);
                m.DisableKeyword("_NORMALMAP");m.DisableKeyword("_MASKMAP");
                return m;
            }
            canvas=Mat("Yellow / coated ripstop",1,1,.89f,.655f);
            canvas.SetFloat("_CoatMask",.34f);
            latex=Mat("Rubber",.099f,.099f,.096f,.31f);
            edge=Mat("Joint",.18f,.182f,.168f,.42f);
            metal=Mat("Parkerised",.31f,.31f,.29f,.55f,.56f);
            ochre=Mat("Seam",.94f,.67f,.073f,.28f);
            glass=Mat("Optics",.061f,.112f,.144f,.91f,.42f);
            ivory=Mat("Paper",.8f,.727f,.537f,.2f);
            beacon=Mat("Vermilion",.64f,.085f,.03f,.27f);
            beacon.SetColor("_EmissiveColor",new Color(6.25f,.063f,.016f));
            rig=Root(p.transform,"Canary");cloth=Own(new Mesh{name="Canary | yellow shell"});
            skin=rig.gameObject.AddComponent<SkinnedMeshRenderer>();
            Load(data);
            belt=Node(joint[0],"Sample pouch");belt.localPosition=V(0,.047f,.004f);
            right=Root(p.eye.transform,"Field torch");left=Root(p.eye.transform,"Pocket camera");
            glove=Root(p.eye.transform,"Reach");
            // Shared by both devices; raised lettering and the LCD use separate finishes.
            var phosphor=Mat("Display markings",.45f,1,.85f,.4f);
            phosphor.SetColor("_EmissiveColor",new Color(.57f,2.78f,1.84f));
            var view=Mat("Monitor glass",.017f,.09f,.08f,.75f);
            view.SetColor("_EmissiveColor",new Color(.035f,.28f,.22f));
            LoadDevices(new[]{
                Mat("Overmould",.058f,.063f,.071f,.43f),Mat("Slate",.24f,.312f,.37f,.62f,.43f),
                Mat("Graphite",.124f,.15f,.17f,.54f,.44f),Mat("Nickel",.66f,.713f,.77f,.71f,.62f),
                Mat("Amber",.96f,.36f,.04f,.59f,.24f),glass,ivory,beacon,phosphor,
                Mat("Socket",.018f,.023f,.032f,.47f),view,Mat("Emitter",1,.84f,.41f,.71f)
            });
            Props();right.gameObject.SetActive(false);left.gameObject.SetActive(false);glove.gameObject.SetActive(false);
            fixture=Root(null,"Level 0 | maintenance details");
            clue=Node(fixture,"Field slip");
            Box(ivory,V(0,0,.002f),V(.149f,.197f,.002f));
            Box(ochre,V(.006f,.094f,.004f),V(.079f,.029f,.002f),6);
            Box(edge,V(-.014f,.055f,.004f),V(.097f,.011f,.001f));
            Box(ochre,V(.049f,.055f,.004f),V(.014f,.014f,.001f));
            for(int i=0;i<8;i++)
                Box(metal,V(-.01f,.027f-i*.011f,.004f),V(i%3==0?.078f:.11f,.002f,.001f));
            Box(ochre,V(.038f,-.075f,.004f),V(.041f,.01f,.001f),-9);
            Finish(clue);
            for(int i=0;i<trims.Length;i++)
            {
                var item=trims[i]=Node(fixture,i%3==0?"Bakelite outlet":i%3==1?"Lifted seam":"Repair witness");
                if(i%3==0)
                {
                    Box(edge,V(0,0,.004f),V(.078f,.132f,.009f));
                    Box(ivory,V(0,0,.01f),V(.074f,.128f,.008f));
                    for(int a=-1;a<=1;a+=2)
                    {
                        Tube(metal,V(0,.052f*a,.014f),.002f,.002f);
                        for(int b=-1;b<=1;b+=2)Box(latex,V(b*.009f,.025f*a,.014f),V(.003f,.012f,.002f));
                        Tube(edge,V(0,.025f*a-.013f,.014f),.003f,.002f);
                    }
                }
                else if(i%3==1)
                {
                    var paper=Node(item,"Lifted corner");
                    paper.localScale=V(.55f,.71f,.47f);
                    p.FitPattern(paper,5+i%3);
                }
                else
                {
                    p.Scores(item,V(0,0,.0008f),.49f,43+i);
                }
                Finish(item);
            }
        }
        // Re-use a bounded set of details. Sample the room only after a seam change.
        // A second surface check keeps rectangles away from corners and doorways.
        bool Place(Transform item,Vector3 at,Vector3 dir,float width,float height)
        {
            if(!Physics.Raycast(at,dir,out var hit,15f,~0,QueryTriggerInteraction.Ignore)
                ||hit.collider==p.body||Mathf.Abs(hit.normal.y)>.05f||hit.distance<.36f)return false;
            var n=hit.normal;var tangent=Vector3.Cross(Vector3.up,n);
            for(int a=-1;a<=1;a+=2)for(int b=-1;b<=1;b+=2)
            {
                var v=hit.point+tangent*(a*width)+Vector3.up*(b*height);
                if(!Physics.Raycast(v+n*.065f,-n,out var other,.08f,~0,QueryTriggerInteraction.Ignore) ||
                    Mathf.Abs(other.distance-.065f)>.003f||other.collider!=hit.collider)return false;
            }
            item.SetPositionAndRotation(hit.point+n*.003f,Quaternion.LookRotation(n));
            item.gameObject.SetActive(true);return true;
        }
        public void Dress()
        {
            Physics.SyncTransforms();
            reaching=false;hint=reach=0;
            home=!p.stream.Inside; stamp=p.stream.Cell;
            int seed=home?0:unchecked((stamp.x*73856093 ^ stamp.y*19349663 ^ p.stream.Kind*47)&0x7fffffff);
            slot=home?0:1+seed%(taken.Length-1);note=seed%4;
            clue.gameObject.SetActive(false);foreach(var t in trims)t.gameObject.SetActive(false);
            if(p.inDepot)return;
            var origin=home?Vector3.zero:EndlessHall.Stage;
            var random=new System.Random(seed);
            if(!taken[slot]&&(home||p.stream.Kind==11||seed%3==0))
            {
                for(int i=0;i<24;i++)
                {
                    float x=i<4?0:random.Next(-6,7), z=i<4?-7.8f:random.Next(-6,7);
                    Vector3 dir=Quaternion.Euler(0,90*(i%4),0)*Vector3.forward;
                    if(Place(clue,origin+V(x,1.26f,z),dir,.102f,.13f))break;
                }
            }
            for(int i=0;i<trims.Length;i++)
            {
                float h=i%3==0?.315f:i%3==1?1.18f:.79f;
                for(int j=0;j<7;j++)
                {
                    var start=origin+V(random.Next(-81,82)*.1f,h,random.Next(-80,81)*.1f);
                    var dir=Quaternion.Euler(0,90*random.Next(4),0)*Vector3.forward;
                    if(!Place(trims[i],start,dir,.07f,i%3==1?.245f:.09f))continue;
                    if(!clue.gameObject.activeSelf||(trims[i].position-clue.position).sqrMagnitude>.2f)break;
                    trims[i].gameObject.SetActive(false);
                }
            }
        }
        public void ResetHands()
        {
            reach=hint=settle=dip=0;reaching=false;pace=run=effort=0;
            raise=p.wantsTorch?1:0;film=p.recording?1:0;
            p.travelSpeed=0;
        }
        public bool[] CopyNotes()=>(bool[])taken.Clone();
        public void LoadNotes(bool[] data)
        {
            Array.Clear(taken,0,taken.Length);
            if(data!=null)Array.Copy(data,taken,Math.Min(data.Length,taken.Length));
        }
        string ReadNote()
        {
            switch(note)
            {
                case 1:return p.L("巡检记录  /  熄灯处别停留太久。","LOG  /  Don't linger under dead tubes.");
                case 2:return p.L("巡检记录  /  潮湿的地毯上，脚步声会变闷。","LOG  /  Wet carpet muffles your steps.");
                case 3:return p.L("巡检记录  /  我绕了回来，墙上的记号却不见了。","LOG  /  I came back. My marks were gone.");
                default:return p.L("巡检记录  /  窄缝里按住 E，松手可以退回。","LOG  /  Hold E in a gap. Release to back out.");
            }
        }
        bool CanRead()
        {
            if(!clue.gameObject.activeInHierarchy||p.motion.side||p.red.Inside||p.motion.blocked||p.NearestGap()>=0)return false;
            var head=p.eye.transform;
            var d=clue.position-head.position;float range=d.magnitude;
            if(range>1.8f || range<.09f || Vector3.Dot(head.forward,d)<.934f*range ||
                Vector3.Dot(clue.forward,d)>-.2f*range)return false;
            return !Physics.Raycast(head.position,d.normalized,range-.024f,~0,QueryTriggerInteraction.Ignore);
        }
        void Interact(float dt,bool use)
        {
            hint=Mathf.Max(0,hint-dt);
            if(reaching)
            {
                reach+=dt;
                if(reach>=.225f&&!taken[slot])
                {
                    if(CanRead()){taken[slot]=true;hint=4.6f;clue.gameObject.SetActive(false);}
                    else {reaching=false;reach=0;}
                }
                if(reach>=.53f){reaching=false;reach=0;}
            }
            else if(CanRead() && (p.actionHint==null || p.actionHint==p.L("E   拾取巡检便笺","E   Pick up field note")))
            {
                p.actionHint=p.L("E   拾取巡检便笺","E   Pick up field note");
                if(use){reaching=true;reach=.001f;}
            }
            if(hint>0&&p.actionHint==null&&!p.red.Inside)p.actionHint=ReadNote();
        }

        float ClearanceScale(Vector3 goal)
        {
            var c=p.eye.transform;
            Vector3 ray=c.TransformDirection(goal);
            float length=ray.magnitude;
            int count=Physics.SphereCastNonAlloc(c.position,.077f,ray/length,hits,length+.07f,~0,QueryTriggerInteraction.Ignore);
            float factor=1;
            for(int i=0;i<count;i++)if(hits[i].collider!=p.body)
                factor=Mathf.Min(factor,(hits[i].distance-.017f)/length);
            return Mathf.Clamp(factor,.12f,1f);
        }
        // Never cross-fade a raised hand through the inspection or marking UI.
        public void ClearForeground(){
            right.gameObject.SetActive(false);left.gameObject.SetActive(false);glove.gameObject.SetActive(false);
            reach=0;reaching=false;
        }
        void Aim(Transform item,Vector3 at,Quaternion rot,float lift)
        {
            var on=lift>.008f&&!p.bagOpen&&p.toolMode<0;
            if(item.gameObject.activeSelf!=on)item.gameObject.SetActive(on);
            item.localRotation=rot;
            var front=item==right?V(0,0,.122f):item==left?V(0,.058f,.118f):V(0,.024f,.121f);
            float space=on?ClearanceScale(at+rot*front):1;
            item.localPosition=at*space;
            item.localScale=Vector3.one*space;
        }
        void BodyPose(float duck,float bob,float side,float swing)
        {
            float bend=Mathf.Acos(Mathf.Clamp01(1-duck*.565f))*Mathf.Rad2Deg;
            float drop=.77f*(1-Mathf.Cos(bend*Mathf.Deg2Rad));
            rig.localPosition=V(0,0,-.254f-.044f*duck);
            rig.localRotation=Quaternion.Euler(0,side*69*p.motion.sign,0);
            // Pelvis moves with the leg arcs. Sole height is independent of head pitch.
            joint[0].localPosition=V(.009f*swing,.86f-drop-.008f*bob,0);
            float gaze=Mathf.SmoothStep(0,1,Mathf.InverseLerp(47,83,p.pitch));
            joint[1].localRotation=Quaternion.Euler(-32-4*duck-9*gaze,4*swing,0);
            belt.localPosition=V(0,.038f,-.038f-.065f*gaze);
            belt.localScale=V(.86f,.88f,.76f);
            joint[2].localRotation=Quaternion.Euler(p.pitch*.42f,0,0);
            for(int i=0;i<2;i++)
            {
                int k=3+i*3;
                float s=i==0?-1:1, lift=Mathf.Max(0,Mathf.Cos(phase)*s)*pace;
                float arc=s*swing*(16+run*9)*(1-.6f*duck);
                float fold=(p.motion.ground?lift*18:19)*(1-.8f*duck);
                joint[k].localRotation=Quaternion.Euler(-bend-arc-fold*.43f,0,0);
                joint[k+1].localRotation=Quaternion.Euler(2*bend+fold,0,0);
                joint[k+2].localRotation=Quaternion.Euler(-bend+arc-fold*.48f,0,0);
                joint[k+6].localRotation=Quaternion.Euler(arc,0,0);
                joint[k+7].localRotation=Quaternion.Euler(-9-18*run,0,0);
            }
        }
        public void Tick(float dt,bool interact)
        {
            time+=dt;p.FinderTick(dt);
            bool showBody=!p.bagOpen&&p.toolMode<0;
            if(rig.gameObject.activeSelf!=showBody)rig.gameObject.SetActive(showBody);
            if(home==p.stream.Inside||(!home&&stamp!=p.stream.Cell))Dress();
            Interact(dt,interact);
            var speed=Mathf.Min(4.15f,p.travelSpeed);
            pace=Mathf.MoveTowards(pace,p.motion.ground?Mathf.Clamp01(speed*.72f):0,dt*7);
            run=Mathf.MoveTowards(run,Mathf.InverseLerp(2.26f,4.1f,speed),dt*4.6f);
            float duck=Mathf.InverseLerp(Stand,Crouch,p.body.height);
            float side=p.motion.lean;
            float stress=Mathf.Clamp01((45-(float)p.sanity.Points)/45);
            float oxygen=Mathf.Max(Mathf.Max(stress,run),side*.73f);
            effort=Mathf.MoveTowards(effort,oxygen,dt*(effort<oxygen?.88f:.21f));
            if(p.motion.ground)phase=Mathf.Repeat(phase+dt*speed*Mathf.PI/Mathf.Lerp(Mathf.Lerp(.77f,.59f,duck),.95f,run),2*Mathf.PI);
            float swing=Mathf.Sin(phase)*pace;
            float bob=Mathf.Abs(Mathf.Cos(phase))*pace;
            if(p.landed)dip=.038f;
            dip=Mathf.MoveTowards(dip,0,dt*.207f);
            settle=Mathf.MoveTowards(settle,p.motion.ground?0:1,dt*7);
            BodyPose(duck,bob,side,swing);p.Shoulder(swing,bob,run,pace);
            float away=p.motion.side?1:Mathf.Clamp01(side*.75f);
            raise=Mathf.MoveTowards(raise,p.wantsTorch&&!p.Drinking&&!p.bagOpen?1:0,dt*4.85f);
            film=Mathf.MoveTowards(film,p.recording&&!p.Drinking&&!p.bagOpen&&p.rummage<=0&&!reaching&&p.hold<.045f?1:0,dt*4.1f);
            float r=Mathf.SmoothStep(0,1,raise),v=Mathf.SmoothStep(0,1,film);
            float sway=.0045f*Mathf.Sin(p.breathAngle)*(1+effort)+(.012f+run*.003f)*swing-p.bruise*.021f;
            float y=.004f*Mathf.Sin(time*1.7f)+.012f*bob-dip-.027f*run-.021f*settle-.042f*away;
            float space=1-.46f*away;
            Aim(right,V((.203f+sway)*space,-.107f+y-.32f*(1-r),.382f-.026f*run),
                Quaternion.Euler(-7+28*(1-r)+run*12,-5+3*swing,-4+6*run),r);
            Aim(left,V((-.205f+sway*.54f)*space,-.157f+y*.65f-.309f*(1-v),.391f),
                Quaternion.Euler(-4+24*(1-v),5+2*swing,-4),v);
            float progress=Mathf.Max(Mathf.Sin(Mathf.PI*Mathf.Clamp01(reach/.53f)),Mathf.SmoothStep(0,1,p.hold*1.95f));
            progress=Mathf.Max(progress,p.HandLift);
            Aim(glove,V(-.164f+.125f*progress,-.336f+.287f*progress,.27f+.173f*progress),
                Quaternion.Euler(-10,13,-38),progress);
            // The crown ends at 119.72 mm. Keep the beam just past it, including during wall pull-in.
            // When opening a bottle, the hidden torch was still lighting the underside of the sleeve.
            var stow=(p.Drinking||p.bagOpen) && !right.gameObject.activeSelf;
            if(stow)p.torch.enabled=false;
            else if(lampStowed)p.LampPower();
            lampStowed=stow;
            var beam=p.torch.transform;
            var source=right.localPosition+right.localRotation*V(0,0,.122f)*right.localScale.x;
            beam.localPosition=Vector3.Lerp(torchOrigin,source,r);
            beam.localRotation=Quaternion.Slerp(torchAxis,Quaternion.LookRotation(V(0,0,4.2f)-beam.localPosition),r);
        }
        public float ClothLevel=>.023f*pace+.071f*run+.051f*settle+.085f*(reaching?1:0);
        public float BreathLevel=>.017f+.174f*effort;
    }

    void OnGUI()
    {
        if(!paused&&Event.current.type!=EventType.Repaint)return;
        if(label==null)
        {
            label=new GUIStyle(GUI.skin.label);
            button=new GUIStyle(GUI.skin.button){fontSize=22};
            if(chinese){label.font=uiFont;button.font=uiFont;}
        }
        var matrix=GUI.matrix;
        float scale=HudScale;
        GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
        float w=Screen.width/scale,h=Screen.height/scale;
        if(pairRun&&LanPair.Recovering){
            int left=LanPair.Left;
            Fill(0,0,w,h,new Color(.012f,.009f,.006f,.62f));
            TextAt(w*.5f-390,h*.44f,780,54,L("信号中断  /  正在恢复连接","SIGNAL LOST  /  RECONNECTING"),29,Amber,TextAnchor.MiddleCenter);
            TextAt(w*.5f-440,h*.44f+56,880,44,L("已保留现场   ","Room held   ")+(left/60)+":"+(left%60).ToString("00")+
                L("     R  立即重试     ESC  离开联机","     R  Retry     ESC  Leave"),20,Color.white,TextAnchor.MiddleCenter);
            GUI.matrix=matrix;return;
        }
        if(CutMask(w,h)){GUI.matrix=matrix;return;}
        if(!paused&&Time.unscaledTime<displayHint){
            Fill(w*.5f-177,h-207,354,40,new Color(.025f,.023f,.018f,.78f));
            TextAt(w*.5f-177,h-207,354,40,PictureMode,17,Amber,TextAnchor.MiddleCenter);
        }
        if(Dead){DeathScreen(w,h);GUI.matrix=matrix;return;}
        if(!paused&&!red.Blind)VitalPanel();
        if(!paused&&monitor)
        {
            if(pairRun){
                Fill(w-319,96,295,143,new Color(0,0,0,.58f));
                TextAt(w-313,97,283,141,netLabel,16,Amber,TextAnchor.MiddleCenter);
            }
            Fill(w-319,20,295,76,new Color(0,0,0,.53f));
            TextAt(w-310,22,272,68,(GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset?"HDRP":"CHECK")+"    "+Screen.width+" x "+Screen.height+
                "\nTAA  |  "+(recording?"TAPE":"EYE")+"  |  "+(fps>0?fps.ToString("0.0")+" FPS":"..."),18,Color.white,TextAnchor.MiddleCenter);
        }
        if(!paused&&recording&&!bagOpen)
        {
            int t=(int)elapsed;
            Fill(47,179,10,10,new Color(.95f,.16f,.09f));
            TextAt(65,164,56,40,"REC",19,Color.white);
            Signal(w,h);
            TextAt(54,h-95,350,42,"SP    "+(t/3600).ToString("00")+":"+(t/60%60).ToString("00")+":"+(t%60).ToString("00"),21,Color.white);
        }
        if(!paused&&!Dead&&!red.Blind&&muted){
            Fill(w-266,111,242,38,new Color(.023f,.02f,.014f,.8f));
            TextAt(w-265,111,240,38,L("已静音  ·  M 恢复声音","Muted  /  M to unmute"),17,Amber,TextAnchor.MiddleCenter);
        }
        if(!paused&&!Dead&&!red.Blind&&(coordinates||practice))PracticeInfo(w,h);
        if(!bagOpen&&!HandsBusy&&!paused&&!Dead&&!red.Blind&&actionHint!=null)
        {
            Fill(w/2-254,h-163,508,42,new Color(.035f,.027f,.014f,.78f));
            TextAt(w/2-250,h-162,500,40,actionHint,19,Amber,TextAnchor.MiddleCenter);
        }
        if(!paused&&!Dead&&!bagOpen&&!red.Blind)JourneyHUD(w,h);
        ShiftHUD(w,h);
        ObjectiveHUD(w,h);
        if(red.Inside){
            float veil=Mathf.Max(red.Darkness,Ease01(redBlink/.12f));
            if(veil>0)Fill(-1,-1,w+2,h+2,new Color(0,0,0,veil));
        }
        if(paused && overlay!=Overlay.Pause)
        {
            if(overlay==Overlay.Console)CommandPanel(w,h);else PracticeMenu(w,h);
            GUI.matrix=matrix;return;
        }
        if(paused)PauseSheet(w,h);
        GUI.matrix=matrix;
    }
}

public sealed partial class HdrpWalk
{
    // Crossing. New materials, the imported CC0 meshes and the light rig belong
    // to this scene only. Never change a shared asset or a baked gallery light.
    static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
    static Color RGB(float r,float g,float b)=>new Color(r,g,b);
    readonly List<UnityEngine.Object> owned=new List<UnityEngine.Object>();
    T Keep<T>(T item) where T:UnityEngine.Object {owned.Add(item);return item;}
    Transform art,homeArt,preview,depot,bottle,mirage,rareRoom;
    Material template,concrete,crateMat,rackMat,lineMat,valveMat,graphite,gunmetal,
        honey,amberLamp,tube,patina,tar,tear,underlay,voidMat;
    Mesh stockBox,stockRack,stockPipe,stockValve,brick,round;
    Transform NodeAt(Transform parent,string title,Vector3 point)
    {
        var o=new GameObject(title).transform;o.SetParent(parent,false);o.localPosition=point;return o;
    }
    Material Finish(string name,Color c,float smooth=.25f,float metal=0,bool emit=false)
    {
        var m=Keep(new Material(emit?Emitter:template));
        m.name=name;m.SetTexture("_BaseColorMap",Texture2D.whiteTexture);
        m.SetTextureScale("_BaseColorMap",Vector2.one);m.SetTextureOffset("_BaseColorMap",Vector2.zero);
        m.SetColor("_BaseColor",emit?Color.white:c);m.SetColor("_EmissiveColor",emit?c:Color.black);
        m.SetFloat("_Metallic",metal);m.SetFloat("_Smoothness",smooth);
        m.DisableKeyword("_NORMALMAP");m.DisableKeyword("_MASKMAP");
        return m;
    }
    Texture2D ReadPhoto(System.IO.BinaryReader r,int kind)
    {
        int n=r.ReadInt32();if(n<=0||n>16000000)throw new System.IO.InvalidDataException("Bay JPEG");
        var t=Keep(new Texture2D(2,2,TextureFormat.RGBA32,true,kind!=0));
        if(!t.LoadImage(r.ReadBytes(n),kind!=2))throw new System.IO.InvalidDataException("Bay stock");
        if(kind==2)
        {
            // Pack AO/roughness/metal into HDRP metallic, AO, detail and smoothness.
            var pix=t.GetPixels32();
            for(int k=0;k<pix.Length;k++)
            {
                var a=pix[k];pix[k]=new Color32(a.b,a.r,0,(byte)(255-a.g));
            }
            t.Reinitialize(t.width,t.height,TextureFormat.RGBA32,true);
            t.SetPixels32(pix);t.Apply(true,true);
        }
        t.wrapMode=TextureWrapMode.Repeat;t.anisoLevel=6;return t;
    }
    Material Stock(System.IO.BinaryReader r,string name)
    {
        var m=Finish(name,Color.white);
        m.SetTexture("_BaseColorMap",ReadPhoto(r,0));m.SetTexture("_NormalMap",ReadPhoto(r,1));
        m.SetTexture("_MaskMap",ReadPhoto(r,2));
        m.SetFloat("_NormalScale",.73f);m.SetFloat("_SmoothnessRemapMin",.09f);
        m.SetFloat("_SmoothnessRemapMax",.74f);m.SetFloat("_MetallicRemapMax",1);
        m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");m.EnableKeyword("_NORMALMAP");m.EnableKeyword("_MASKMAP");
        return m;
    }
    Mesh StockMesh(System.IO.BinaryReader r,string name)
    {
        var m=Keep(new Mesh{name=name});int n=r.ReadInt32();if(n<3||n>65535)throw new System.IO.InvalidDataException(name);
        Vector3 V()=>P(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        var v=new Vector3[n];var normals=new Vector3[n];var uv=new Vector2[n];
        for(int i=0;i<n;i++){v[i]=V();normals[i]=V();uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());}
        int count=r.ReadInt32();if(count<3||count>500000)throw new System.IO.InvalidDataException(name);
        var tri=new int[count];for(int i=0;i<count;i++)tri[i]=r.ReadUInt16();
        m.vertices=v;m.normals=normals;m.uv=uv;m.triangles=tri;m.RecalculateTangents();m.RecalculateBounds();
        return m;
    }
    void Palette()
    {
        Mesh Primitive(PrimitiveType k)
        {
            var o=GameObject.CreatePrimitive(k);o.SetActive(false);
            var m=o.GetComponent<MeshFilter>().sharedMesh;
            if(Application.isPlaying)Destroy(o);else DestroyImmediate(o);
            return m;
        }
        brick=Primitive(PrimitiveType.Cube);round=Primitive(PrimitiveType.Cylinder);
        template=Surface;
        if(!inDepot&&Application.isPlaying){
            using var p=new System.IO.BinaryReader(new System.IO.MemoryStream(Resources.Load<TextAsset>("PaperPipe").bytes));
            lineMat=Stock(p,"Pipe / paper");stockPipe=StockMesh(p,"Ceiling / pipe");
        }else using(var r=new System.IO.BinaryReader(new System.IO.MemoryStream(Resources.Load<TextAsset>("BayStock").bytes)))
        {
            if(r.ReadInt32()!=0x31594142)throw new System.IO.InvalidDataException("Bay version");
            concrete=Stock(r,"Poly Haven / Concrete Floor 02");crateMat=Stock(r,"Poly Haven / Wooden Crate 01");
            rackMat=Stock(r,"Poly Haven / Steel Frame Shelves 01");lineMat=Stock(r,"Poly Haven / Industrial Pipes 01 A");
            valveMat=Stock(r,"Poly Haven / Industrial Pipes 01 B");
            stockBox=StockMesh(r,"Rope handled supply case");stockRack=StockMesh(r,"Steel shelving");
            stockPipe=StockMesh(r,"Flanged riser");stockValve=StockMesh(r,"Branch");
        }
        graphite=Finish("Coal",RGB(.104f,.119f,.132f),.38f);
        gunmetal=Finish("Galvanized",RGB(.39f,.43f,.446f),.54f,.52f);
        honey=Finish("Traffic paint",RGB(.91f,.56f,.102f),.45f);
        tube=Finish("Strip",RGB(138,170,186),.2f,0,true);
        amberLamp=Finish("Pilot",RGB(76,28,4),.22f,0,true);
        patina=Finish("Service green",RGB(.122f,.29f,.27f),.37f);
        tar=Finish("Bitumen",RGB(.068f,.059f,.044f),.13f);
        tear=Finish("Paste",RGB(.796f,.682f,.417f),.11f);
        underlay=Finish("Under paper",RGB(.408f,.342f,.24f),.12f);
        voidMat=Finish("Afterimage",RGB(.012f,.009f,.006f),.02f);
    }
    void Solid(Transform parent,Vector3 center,Vector3 size)
    {
        var box=parent.gameObject.AddComponent<BoxCollider>();box.center=center;box.size=size;
    }
    Transform Part(Transform parent,Mesh m,Material mat,Vector3 center,Vector3 size,float yaw=0,float tilt=0)
    {
        var t=NodeAt(parent,m.name,center);
        t.localRotation=Quaternion.Euler(tilt,yaw,0);t.localScale=size;
        t.gameObject.AddComponent<MeshFilter>().sharedMesh=m;
        var renderer=t.gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=mat;
        renderer.shadowCastingMode=mat==tube||mat==amberLamp?ShadowCastingMode.Off:ShadowCastingMode.On;
        return t;
    }
    Transform Slab(Transform p,Material m,float x,float y,float z,float w,float h,float d,bool hard=false)
    {
        if(hard)Solid(p,P(x,y,z),P(w,h,d));
        return Part(p,brick,m,P(x,y,z),P(w,h,d));
    }
    void Prop(Transform p,Mesh m,Material mat,Vector3 at,Vector3 extent,bool hard=true)
    {
        var b=m.bounds;
        var scale=P(extent.x/b.size.x,extent.y/b.size.y,extent.z/b.size.z);
        Part(p,m,mat,at-Vector3.Scale(scale,b.center),scale);
        if(hard)Solid(p,at,extent);
    }
    // Collapse rigid detail by finish, leaving only the colliders on the parent.
    void Batch(Transform root)
    {
        var groups=new Dictionary<Material,List<CombineInstance>>();
        foreach(var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            var mat=mf.GetComponent<Renderer>().sharedMaterial;
            if(!groups.TryGetValue(mat,out var g))groups.Add(mat,g=new List<CombineInstance>());
            g.Add(new CombineInstance{mesh=mf.sharedMesh,transform=root.worldToLocalMatrix*mf.transform.localToWorldMatrix});
            mf.gameObject.SetActive(false);
            if(Application.isPlaying)Destroy(mf.gameObject);else DestroyImmediate(mf.gameObject);
        }
        foreach(var kv in groups)
        {
            long total=0;foreach(var piece in kv.Value)total+=piece.mesh.vertexCount;
            var batch=Keep(new Mesh{name=kv.Key.name,indexFormat=total>=65535?IndexFormat.UInt32:IndexFormat.UInt16});
            batch.CombineMeshes(kv.Value.ToArray(),true,true);
            var node=Part(root,batch,kv.Key,Vector3.zero,Vector3.one);
            if(depot&&root.IsChildOf(depot)){
                node.GetComponent<Renderer>().staticShadowCaster=true;
                if(Application.isPlaying)batch.UploadMeshData(true);
            }
        }
    }
    void Distress()
    {
        homeArt=NodeAt(art,"L0 / paper and leaks",Vector3.zero);
        // Recess interiors, exposed runs, a dropped corner. No solid is added at head height.
        foreach(var q in new[]{P(2.1f,2.8f,-7.5f),P(-6.9f,2.8f,-.9f),P(7.5f,2.8f,5.7f)})
        {
            var panel=NodeAt(homeArt,"Open ceiling",q);
            Slab(panel,tar,0,0,0,1.18f,.014f,.58f);
            for(int k=-1;k<=1;k++)
                Part(panel,stockPipe,lineMat,P(0,-.051f,.14f*k),P(.38f,.615f,.38f)).localRotation=Quaternion.Euler(0,0,90);
            Slab(panel,underlay,.308f,-.126f,.143f,.57f,.021f,.316f).localRotation=Quaternion.Euler(31,0,-7);
            Slab(panel,graphite,-.3f,-.09f,.235f,.028f,.178f,.018f);
        }
        int defects=0;
        foreach(var cold in coldBulbs)
        {
            if(!cold||!cold.gameObject.activeInHierarchy||Mathf.Abs(cold.position.x)>14||Mathf.Abs(cold.position.z)>14)continue;
            var at=cold.position;
            Slab(homeArt,gunmetal,at.x,at.y-.112f,at.z,1.06f,.024f,.041f).localRotation=Quaternion.Euler(0,0,-8);
            Slab(homeArt,graphite,at.x+.49f,at.y-.15f,at.z,.017f,.24f,.019f);
            if(++defects==3)break;
        }
        Batch(homeArt);RaggedPaper();Clues();
        // Transparent dye above the carpet; no volumetric blobs or shadows.
        void Wick(float x,float z,float angle,float seed,float size){
            var mat=Keep(new Material(Resources.Load<Shader>("DockWater")){name="Wick / fibres",renderQueue=2972});
            mat.SetFloat("_Mode",4);mat.SetFloat("_Seed",seed);
            var decal=FilmPlane(homeArt,mat,P(x,.003f,z),P(2.24f*size,1.48f*size,1),"Moisture");
            decal.localRotation=Quaternion.Euler(90,angle,0);
        }
        Wick(7,4,19,7.2f,1);Wick(-4.9f,-1.7f,-38,2.47f,.77f);
        MakeWindow();
    }

    // Three aisles, lateral crossovers, an open loading apron, and a shutter at the far end.
    static readonly Vector3 Yard=P(0,0,320),Seam=P(3.9f,1.18f,-10.16f);
    static readonly Vector3 Shutter=Yard+P(0,1.3f,14.74f),Supply=Yard+P(6.6f,1.003f,3.6f);
    static readonly Vector3[] Pools={P(-1.6f,0,-7),P(4.8f,0,1.6f),P(-6.9f,0,8),P(.42f,0,11)};
    static bool OnPuddle(Vector3 world)
    {
        var pos=world-Yard;
        if(Flooded(pos))return true;
        for(int i=0;i<Pools.Length;i++){
            var d=pos-Pools[i];float x=d.x/1.52f,z=d.z;
            if(Mathf.Abs(x)>1.3f||Mathf.Abs(z)>1.3f)continue;
            float a=Mathf.Atan2(z,x),seed=i*1.77f;
            float extent=.86f+.104f*Mathf.Sin(3*a+seed)+.083f*Mathf.Cos(5*a-seed)+.051f*Mathf.Sin(9*a+1.4f*seed);
            if(x*x+z*z<extent*extent)return true;
        }
        return false;
    }
    readonly List<Light> yardLights=new List<Light>();
    Light localGlow;
    Light Lamp(Transform root,Vector3 point,float power,float range,bool shadow,Color tint)
    {
        var g=NodeAt(root,"Industrial / cold fill",point).gameObject;
        var hd=g.AddHDLight(LightType.Point);
        var l=g.GetComponent<Light>();l.range=range;l.lightUnit=LightUnit.Candela;l.intensity=power;
        l.color=tint;hd.EnableShadows(shadow);
        // Fade distant emitters without changing circuit state or AI light sampling.
        hd.fadeDistance=Mathf.Max(35f,range*2.8f);
        if(shadow){
            hd.shadowFadeDistance=16f;
            hd.SetShadowResolutionOverride(true);hd.SetShadowResolution(512);
            // 2048 atlas. Reserve at most two cubes (12 of 16 tiles). Only
            // immutable batches are static; props, leaves, actors and torch remain live.
            if(Application.isPlaying&&inDepot&&point.x>20f&&
                ((Mathf.Abs(point.x-25)<.01f&&point.z==0)||(point.x==33&&point.z==25))){
                hd.alwaysDrawDynamicShadows=true;
                hd.shadowUpdateMode=ShadowUpdateMode.OnEnable;
                atlasLights.Add(hd);
            }
        }
        return l;
    }
    void BuildDepot()
    {
        depot=NodeAt(art,"Level 1 / parking deck 01",Yard);
        var shell=NodeAt(depot,"Concrete shell / stock",Vector3.zero);
        Material Tiled(float width,float height,float scale)
        {
            var m=Keep(new Material(concrete));m.SetTextureScale("_BaseColorMap",new Vector2(width/scale,height/scale));
            m.SetColor("_BaseColor",RGB(.81f,.87f,.94f));return m;
        }
        LoadDock();
        var ground=Tiled(22,30,3.7f);var side=Tiled(30,4.6f,3.6f);var end=Tiled(22,4.6f,3.6f);
        Slab(shell,ground,0,-.11f,0,22.4f,.22f,30.4f,true);
        Slab(shell,ground,0,4.7f,0,22.4f,.22f,30.4f,true);
        foreach(int s in new[]{-1,1})
        {
            Slab(shell,end,0,2.3f,15.1f*s,22,4.6f,.2f,true);
            foreach(int edge in new[]{-1,1}){
                float z=8.8f*edge;
                Slab(shell,side,11.1f*s,2.3f,z,.2f,4.6f,12.4f,true);
                Slab(shell,patina,10.978f*s,.66f,z,.044f,.94f,12.4f);
                Slab(shell,honey,10.946f*s,1.23f,z,.031f,.063f,12.4f);
                Slab(shell,graphite,10.94f*s,.08f,z,.12f,.16f,12.4f);
                Slab(shell,gunmetal,11*s,1.47f,edge*2.57f,.37f,2.94f,.13f,true);
                Slab(shell,honey,11*s,1.28f,edge*2.57f,.395f,.46f,.14f);
            }
            Slab(shell,graphite,11.1f*s,3.84f,0,.2f,1.88f,5.2f,true);
            Slab(shell,tear,2.76f*s,.004f,0,.067f,.006f,29.8f);
            for(int j=-4;j<=4;j++)
            {
                Slab(shell,tear,6.97f*s,.003f,3*j,5.85f,.004f,.064f);
                Slab(shell,graphite,0,.001f,3*j+.072f,22,.0024f,.015f);
            }
        }
        for(int j=-2;j<=2;j++)
        {
            float z=6*j;
            Slab(shell,concrete,0,4.32f,z,22,.54f,.57f);
            foreach(int s in new[]{-1,1})
            {
                float x=s*3.74f;
                Slab(shell,concrete,x,2.08f,z,.78f,4.16f,.78f,true);
                Slab(shell,patina,x,.87f,z,.801f,1.32f,.801f);
                Slab(shell,honey,x,1.6f,z,.81f,.083f,.81f);
                Slab(shell,graphite,x,.13f,z,.88f,.26f,.88f,true);
                Slab(shell,concrete,x,3.94f,z,1.32f,.32f,1.32f);
                Slab(shell,tear,x,2.1f,z-.4f,.065f,.39f,.016f);
                for(int n=0;n<j+3;n++)Slab(shell,tear,x+.14f,1.947f+.073f*n,z-.4f,.128f,.032f,.016f);
            }
            float lx=j==0?1.4f:0;
            Fitting(shell,"BEAM",P(lx,3.88f,z));
            yardLights.Add(Lamp(depot,P(lx,3.62f,z),j==0?820:680,10.2f,j==0,RGB(.66f,.83f,1)));
        }
        foreach(int s in new[]{-1,1})
        {
            for(int j=0;j<15;j++)
            {
                float x=s*5.24f;float z=j*2-14;
                Part(shell,stockPipe,lineMat,P(x,3.64f,z),P(1.19f,1.026f,1.19f),0,90);
                if(j%3==2)Slab(shell,gunmetal,x,4.02f,z,.068f,.85f,.056f);
            }
            for(int j=0;j<2;j++)Part(shell,stockPipe,lineMat,P(s*10.61f,1.02f+j*1.92f,-4),Vector3.one);
            Part(shell,stockValve,valveMat,P(s*10.61f,1.4f,-4),Vector3.one,90*s);
            for(int j=0;j<2;j++)
            {
                var at=P(8.72f*s,3.26f,j*15-7);
                Fitting(shell,"BEAM",at,0,.84f,j==1?tube:amberLamp);
                yardLights.Add(Lamp(depot,at-Vector3.up*.16f,532,9.1f,false,j==0?RGB(1,.54f,.221f):RGB(.63f,.78f,1)));
            }
        }
        // Ceiling-mounted service lights bridge the dead band between the parking rows.
        // Keep the shelf readable at night without illuminating the far side of a column.
        foreach(int s in new[]{-1,1})
        {
            float z=s*2.45f;
            Fitting(shell,"BEAM",P(s*6.53f,3.61f,z));
            yardLights.Add(Lamp(depot,P(s*6.53f,3.35f,z),490,7.7f,s>0,RGB(.98f,.87f,.68f)));
            Lamp(depot,P(s*4.76f,2.9f,-s*9.7f),117,7.1f,false,RGB(.68f,.78f,.83f));
        }
        // The supply case sits on its own trestle; shelving and cases have separate collision.
        foreach(int s in new[]{-1,1})
        {
            for(int k=0;k<3;k++)Prop(shell,stockRack,rackMat,P((6.73f+k*1.27f)*s,1.143f,s*4.55f),P(1.19f,2.286f,.55f));
            for(int j=0;j<3;j++)for(int k=0;k<=j;k++)
                Prop(shell,stockBox,crateMat,P((6.05f+1.13f*j)*s,.236f+.469f*k,-s*8.4f),P(1.08f,.47f,.552f));
        }
        for(int j=0;j<2;j++)Prop(shell,stockBox,crateMat,P(6.6f,.22f+j*.44f,3.6f),P(1.04f,.44f,.54f));
        MakeProps();
        DampGround();
        for(int i=0;i<8;i++)Slab(shell,honey,0,.005f,-11+i*3,.13f,.008f,1.21f);
        Place(shell,"door",0,14.76f,0,1.425f,0,false);
        Solid(shell,P(0,1.74f,14.95f),P(4.67f,3.48f,.098f));
        Fitting(shell,"BEAM",P(0,3.53f,14.42f),0,1,amberLamp);
        Place(shell,"red",-3.49f,13.13f,-12,1.07f);
        Place(shell,"cart",7.42f,-6.14f,-24);
        Place(shell,"case",6.32f,-5.28f,47);
        Place(shell,"sign",-5.41f,5.15f,-17,1.21f);
        Place(shell,"can",5.7f,3.64f,21,1.36f);
        Place(shell,"ladder",-9.66f,13.76f,31);
        Place(shell,"rack",-8.19f,13.71f,-5,1.2f);
        Place(shell,"bin",-7.1f,13.26f,-15,1.42f);
        Place(shell,"box",-7.9f,12.72f,21,1.39f);
        Place(shell,"hose",-10.69f,7.32f,-90,1.47f,1.02f,false);
        Batch(shell);BuildDock();
        depot.gameObject.SetActive(false);
    }

    bool inDepot,drank,usingSeam;
    float hold,fade,captionTime,clockDeck,ironAt=9;
    string caption;
    Vector3 homePoint;
    // Device-independent meshes, pooled materials and 44.1 kHz mono one-shots.
    readonly List<(int id,Mesh mesh,Material finish)> tailoring=new List<(int,Mesh,Material)>();
    AudioClip[] soles;
    int lastBoot=-1;
    readonly System.Random bootNoise=new System.Random();
    Material liveFinder,ink,threadInk;
    Shader filmShader;
    float charge=1;
    Transform stainRoot;
    Material Film(string label,int pass,int queue=3000)
    {
        if(!filmShader)filmShader=Resources.Load<Shader>("Seep");
        if(!filmShader||!filmShader.isSupported)throw new Exception("Missing film shader");
        var mat=Keep(new Material(filmShader){name=label,renderQueue=queue});
        mat.SetFloat("_Mode",pass);return mat;
    }
    void PatternBook()
    {
        if(soles!=null)return;
        if(!template)template=Surface;
        var coats=new[]{
            Finish("Nitrile",RGB(.054f,.062f,.069f),.41f),Finish("Knuckle seams",RGB(.119f,.136f,.137f),.34f),
            Finish("Wrist seal",RGB(.174f,.162f,.112f),.52f),Finish("PU laminate",RGB(1,.79f,.026f),.626f),
            Finish("Yellow weld",RGB(.85f,.422f,.031f),.45f),Finish("Exposed gypsum",RGB(.318f,.22f,.139f),.17f),
            Finish("Old paper",RGB(.72f,.554f,.278f),.23f),Finish("Fibrous liner",RGB(.753f,.609f,.357f),.16f)
        };
        foreach(var m in new[]{coats[0],coats[3]}){
            m.SetFloat("_CoatMask",.27f);m.SetFloat("_Metallic",0);
        }
        foreach(var rr in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude,FindObjectsSortMode.None)){
            var m=rr.sharedMaterial;
            if(!m||m.name.IndexOf("Embossed wallpaper",StringComparison.OrdinalIgnoreCase)<0)continue;
            coats[6]=Keep(new Material(m){name="Printed wallpaper"});
            coats[6].SetTextureScale("_BaseColorMap",Vector2.one);break;
        }
        var blob=Resources.Load<TextAsset>("Undertow");
        using var f=new System.IO.BinaryReader(new System.IO.MemoryStream(blob.bytes,false));
        if(f.ReadInt32()!=0x31574553)throw new Exception("SEW1 header");
        int chunks=f.ReadInt32();
        if(chunks<9||chunks>72)throw new Exception("Pattern count");
        Vector3 Read3()=>P(f.ReadSingle(),f.ReadSingle(),f.ReadSingle());
        for(int q=0;q<chunks;q++){
            int id=f.ReadInt32(),mat=f.ReadInt32(),n=f.ReadInt32();
            if((uint)id>10||(uint)mat>=coats.Length||n<3||n>65535)throw new Exception("Pattern");
            var v=new Vector3[n];var normals=new Vector3[n];var uv=new Vector2[n];
            for(int j=0;j<n;j++){
                v[j]=Read3();normals[j]=Read3();
                uv[j]=new Vector2(.45f-v[j].x*.83f,.55f+v[j].y*.83f);
            }
            int len=f.ReadInt32();if(len<3||len>240000||len%3!=0)throw new Exception("Pattern faces");
            var faces=new int[len];
            for(int j=0;j<len;j++){faces[j]=f.ReadUInt16();if(faces[j]>=n)throw new Exception("Index");}
            string kind=(id<5||id>8)?"glove":id==8?"boot":"paper";
            var mesh=Keep(new Mesh{name="Fibre / "+kind+" "+id+"."+mat,vertices=v,normals=normals,uv=uv,triangles=faces});
            if(mat==3&&(id<5||id>8)){
                // Add asymmetric compression creases to the Blender sleeve only; leave the seal untouched.
                var bounds=mesh.bounds;float span=bounds.size.z;
                if(span>.10f){
                    for(int j=0;j<n;j++){
                        var a=v[j];float u=Mathf.InverseLerp(bounds.min.z,bounds.max.z,a.z);
                        float fold=Mathf.Sin(28*u+19*a.x)*.0024f+Mathf.Sin(51*u-24*a.y)*.0017f;
                        v[j]+=normals[j]*(Mathf.Sin(Mathf.PI*u)*(.0031f+fold));
                    }
                    mesh.vertices=v;mesh.RecalculateNormals();mesh.RecalculateBounds();
                }
            }
            if(mat==6)mesh.RecalculateTangents();
            tailoring.Add((id,mesh,coats[mat]));
        }
        soles=new AudioClip[12];
        for(int i=0;i<soles.Length;i++){
            int n=f.ReadInt32();if(n<3000||n>44100)throw new Exception("Boot sample");
            var v=new float[n];for(int j=0;j<n;j++)v[j]=f.ReadInt16()/32768f;
            var c=Keep(AudioClip.Create((i<6?"Dry ":"Wet ")+i,n,1,44100,false));
            if(!c.SetData(v,0))throw new Exception("Foley upload");soles[i]=c;
        }
        if(f.BaseStream.Position!=f.BaseStream.Length)throw new Exception("SEW1 length");
    }
    void FitPattern(Transform anchor,int id)
    {
        PatternBook();
        foreach(var item in tailoring)if(item.id==id){
            var t=Part(anchor,item.mesh,item.finish,Vector3.zero,Vector3.one);
            if(id<5||id>=8)t.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
        }
    }
    AudioClip Sole(bool wet)
    {
        int i=bootNoise.Next(lastBoot<0?6:5);if(lastBoot>=0&&i>=lastBoot)i++;
        lastBoot=i;return soles[(wet?6:0)+i];
    }
    Mesh filmQuad;
    Transform FilmPlane(Transform parent,Material material,Vector3 at,Vector3 scale,string title)
    {
        if(!filmQuad)filmQuad=Keep(new Mesh{name="Contact film",
            vertices=new[]{P(-.5f,-.5f,0),P(.5f,-.5f,0),P(.5f,.5f,0),P(-.5f,.5f,0)},
            normals=new[]{Vector3.back,Vector3.back,Vector3.back,Vector3.back},
            uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up},triangles=new[]{0,2,1,0,3,2}});
        var plane=Part(parent,filmQuad,material,at,scale);
        plane.name=title;plane.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;return plane;
    }
    readonly Material[] films=new Material[4];
    void DampGround()
    {
        for(int i=0;i<Pools.Length;i++){
            var mat=films[i]=Film("Damp film "+i,0,2980);
            mat.SetVector("_Origin",Yard+Pools[i]);mat.SetVector("_Axis",Yard);mat.SetFloat("_Seed",i*1.77f);
            FilmPlane(depot,mat,Pools[i]+Vector3.up*.0106f,P(4.55f,3.02f,1),"Damp film").localRotation=Quaternion.Euler(90,0,0);
        }
    }
    void WaterStep(Vector3 where)
    {
        if(Flooded(where-Yard)){spray=.41f;sprayAt=P(where.x,WaterY+.011f,where.z);}
        var mark=new Vector4(where.x,where.y,where.z,Time.time);
        if(dockWater){
            dockWater.SetVector("_Wake2",dockWater.GetVector("_Wake1"));
            dockWater.SetVector("_Wake1",dockWater.GetVector("_Impulse"));
            dockWater.SetVector("_Impulse",mark);
        }
        foreach(var m in films)m.SetVector("_Impulse",mark);
    }
    void RaggedPaper()
    {
        Scores(homeArt,P(3.9f,1.37f,-10.1718f),1,328);
        int stamp=0;
        foreach(var q in new[]{P(2.98f,1.05f,-10.19f),P(-6,1.76f,-10.19f),P(-4.5f,.73f,-4.19f),
            P(-6,1.14f,5.41f),P(5.1f,1.48f,1.21f),P(-1.5f,.69f,.61f),P(.6f,.91f,-4.19f),P(12.6f,1.71f,-2.39f)}){
            int i=stamp++;
            if(!Physics.Raycast(q+Vector3.forward*.2f,Vector3.back,out var h,.36f,~0,QueryTriggerInteraction.Ignore)
                ||h.normal.z<.96f)continue;
            var root=NodeAt(homeArt,"Paper / folded stock",h.point+h.normal*.0024f);
            root.localScale=P(.99f+.10f*(i%4),.88f+.11f*((i*7)%4),.96f+.06f*(i%3));
            root.rotation=Quaternion.LookRotation(h.normal)*Quaternion.Euler(0,0,(i%5-2)*5);
            FitPattern(root,5+i%3);
        }
    }
    void FinderTick(float dt)
    {
        if(!liveFinder)return;
        charge=Mathf.Clamp(charge+dt*(recording?-1f/2400:1f/960),.04f,1);
        if(!recording)return;
        liveFinder.SetFloat("_Seconds",elapsed);
        liveFinder.SetFloat("_Charge",charge);
        float whisper=0;
        if(mirage&&mirage.gameObject.activeSelf){
            var delta=mirage.position+Vector3.up*1.36f-eye.transform.position;
            whisper=Mathf.Clamp01((Vector3.Dot(delta.normalized,eye.transform.forward)-.65f)*3)*Ease01(ghostClock/1.8f);
        }
        liveFinder.SetFloat("_Amount",Mathf.Max(whisper,fieldStrength));
    }
    // Torn grooves are skins, not rods. One dark bed plus a discontinuous raised lip.
    Material groove,pulp;
    void Scores(Transform parent,Vector3 centre,float scale,int seed)
    {
        if(!template)template=Surface;
        if(!groove){
            groove=Finish("Exposed backing",RGB(.23f,.149f,.073f),.16f);
            pulp=Finish("Frayed lip",RGB(.884f,.718f,.431f),.19f);
        }
        var root=NodeAt(parent,"Torn register",centre);
        root.localScale=Vector3.one*scale;
        var rng=new System.Random(seed);
        float J()=>(float)rng.NextDouble()-.5f;
        var verts=new List<Vector3>();var dark=new List<int>();var light=new List<int>();
        void Strip(List<int> set,int a,int b){
            set.Add(a);set.Add(b);set.Add(a+4);set.Add(a+4);set.Add(b);set.Add(b+4);
        }
        for(int j=0;j<3;j++){
            float len=j==1?.214f:j==0?.173f:.137f;
            float bias=(j-1)*.039f+.006f*J(),y0=-len*.5f+.012f*J()+(j==2?.015f:0);
            float slope=.032f+j*.008f;
            for(int k=0;k<=65;k++){
                float u=k/65f,waist=Mathf.Pow(Mathf.Max(0,Mathf.Sin(u*Mathf.PI)),.69f);
                float x=bias+(u-.5f)*slope+.008f*Mathf.Sin(u*3.79f+j*.37f)+J()*.0019f;
                float y=y0+len*u;
                float w=.00004f+waist*(.0025f+.0021f*J()+.00065f*Mathf.Sin(u*24+j));
                float chip=(k%13==j+1?.0041f:.0008f)+.00084f*J();
                int n=verts.Count;
                verts.Add(P(x-w,y,0));verts.Add(P(x+w,y,.00016f));
                verts.Add(P(x+w+.00046f,y,.00118f*waist));
                verts.Add(P(x+w+chip*waist,y,.00023f));
                if(k<65){
                    if(!(j==2&&k>=42&&k<=44)&&!(j==0&&k==11))Strip(dark,n,n+1);
                    if(k%8<5&&waist>.18f)Strip(light,n+2,n+3);
                }
            }
        }
        var mesh=Keep(new Mesh{name="Scored fibres",vertices=verts.ToArray(),subMeshCount=2});
        mesh.SetTriangles(dark,0);mesh.SetTriangles(light,1);mesh.RecalculateNormals();
        var renderer=Part(root,mesh,groove,Vector3.zero,Vector3.one).GetComponent<Renderer>();
        renderer.sharedMaterials=new[]{groove,pulp};renderer.shadowCastingMode=ShadowCastingMode.Off;
    }

    Material clearBottle;
    Transform gripWrist,capWrist,freeCap;
    void Waterline(float t)
    {
        // Liquid stays horizontal even when the bottle follows the eye. After the
        // swallow the residual volume settles at the heel as the hand lowers.
        Vector3 up=bottle.InverseTransformDirection(Vector3.up);
        float lean=1-Mathf.Abs(up.y);
        float drained=Ease01((t-1.22f)/.59f);
        float fill=Mathf.Lerp(.137f,.012f,drained);
        float height=up.y*.093f+Mathf.Lerp((fill-.093f),Mathf.Lerp(.018f,-.035f,drained),lean);
        height+=Mathf.Sin(t*14)*.003f*Ease01(t/.3f)*(1-Ease01((t-1.88f)/.39f));
        clearBottle.SetVector("_Origin",new Vector4(up.x,up.y,up.z,height));
        clearBottle.SetFloat("_Seconds",t);
    }
    void LiftArms(float tip)
    {
        // Independent forearm axes. The wrists remain joined to the palms, but
        // the cuffs aim at the elbows instead of revolving around the cap.
        var e=eye.transform;
        Vector3 wrist=held.TransformPoint(P(-.084f,.021f,-.029f));
        Vector3 cap=openingHand.TransformPoint(P(.068f,-.003f,-.018f));
        Vector3 leftDir=Vector3.Lerp(P(-.84f,-.38f,-.49f),P(-.86f,-.53f,-.21f),tip);
        gripWrist.SetPositionAndRotation(wrist,Quaternion.LookRotation(e.TransformDirection(-leftDir),e.up));
        capWrist.SetPositionAndRotation(cap,Quaternion.LookRotation(e.TransformDirection(P(-.90f,.62f,.37f)),e.up));
    }

    AudioClip railKnock;
    AudioSource rail;
    bool[] originalNotes;
    void Caption(string message,float seconds=3.6f){caption=message;captionTime=seconds;}
    void StartJourney()
    {
        art=NodeAt(null,"Crossing / per-run",Vector3.zero);
        homeFar=eye.farClipPlane;
        Palette();PrepareSignal();
        if(!inDepot){Distress();BuildMirage();}
        else {
            optic=Resources.Load<Shader>("Slit");drip=Sound(0);twist=Sound(1);swallow=Sound(2);
        }
        if(inDepot||!Application.isPlaying)BuildDepot();
        else MakeProps();
        localGlow=Lamp(art,P(3.94f,1.1f,-9.53f),0,3.1f,false,RGB(.91f,.76f,.52f));
        localGlow.enabled=false;
        echoFoot=Channel("Following",10);rail=Channel("Service knock",18);
        rail.transform.position=Yard+P(-5.2f,3.6f,-2);
        railKnock=Keep(AudioClip.Create("Maintenance / steel only",17640,1,44100,false));
        var wave=new float[17640];var dice=new System.Random(135);float prev=0;
        for(int j=0;j<wave.Length;j++)
        {
            float t=j/44100f;
            prev=Mathf.Lerp(prev,(float)dice.NextDouble()-.5f,.61f);
            wave[j]=prev*1.4f*Mathf.Exp(-55*t)+.42f*Mathf.Sin(820*t)*Mathf.Exp(-33*t)
                +(.087f*Mathf.Sin(6020*t)+.065f*Mathf.Sin(3551*t))*Mathf.Exp(-15*t);
        }
        railKnock.SetData(wave,0);
        if(inDepot||!Application.isPlaying)BuildNight();
        if(!inDepot)ChangeResidue();
        if(inDepot)ShowWorld();
        Caption(L("V 查看干扰  /  B 挎包可取粉笔  /  留意潮痕与水声","V: interference   /   B: chalk. Follow damp marks and drips."),7);
    }
    AudioSource Channel(string title,float distance)
    {
        var a=NodeAt(art,title,Vector3.zero).gameObject.AddComponent<AudioSource>();
        a.spatialBlend=1;a.playOnAwake=false;a.rolloffMode=AudioRolloffMode.Linear;
        a.minDistance=1.8f;a.maxDistance=distance;a.dopplerLevel=0;return a;
    }
    void DisposeJourney()
    {
        if(tapeBuffer)tapeBuffer.Release();

        if(packView)Destroy(packView.gameObject);
        if(held)Destroy(held.gameObject);
        if(art)Destroy(art.gameObject);
        foreach(var resource in owned)if(resource)Destroy(resource);
        owned.Clear();
    }
    void ShowWorld()
    {
        if(depot)depot.gameObject.SetActive(inDepot);
        if(homeArt)homeArt.gameObject.SetActive(!inDepot&&!stream.Inside);
        ResetTrace();localGlow.intensity=0;
        eye.farClipPlane=inDepot?136:homeFar;if(dockFog)dockFog.weight=inDepot?1:0;
        impact=0;ResetBottle();
        usingSeam=false;panelKey=false;hold=clockDeck=0;ironAt=8;
        ClearApparition();
        rail.Stop();
        lastWard=null;if(dripEmitter)dripEmitter.Stop();
        foreach(var src in plantSounds)src.Stop();
        ResetShiftView();
    }
    readonly RaycastHit[] sight=new RaycastHit[12];
    bool Aligned(Vector3 at,float limit)
    {
        var origin=eye.transform.position;var d=at-origin;
        if(d.sqrMagnitude>=limit*limit||d.sqrMagnitude<.004f||
           Vector3.Dot(eye.transform.forward,d.normalized)<(d.sqrMagnitude<.6f?.33f:.62f))return false;
        int n=Physics.RaycastNonAlloc(origin,d.normalized,sight,Mathf.Max(.01f,d.magnitude-.08f),~0,QueryTriggerInteraction.Ignore);
        if(n>=sight.Length)return false;
        for(int i=0;i<n;i++)
            if(sight[i].collider!=body&&!sight[i].transform.IsChildOf(transform))return false;
        return true;
    }
    void ToDeck()
    {
        if(Application.isPlaying){StartDrop();return;}
#if UNITY_EDITOR
        if(!inDepot)homePoint=ReturnPoint(nearCut);
        bool next=!inDepot;
        var place=next?Spot(nearCut):homePoint;
        body.enabled=false;inDepot=next;ShowWorld();Physics.SyncTransforms();
        if(!SafeLanding(place))
        {
            inDepot=!next;ShowWorld();body.enabled=true;
            Caption(L("对面被挡住了。","No landing."));return;
        }
        var saved=new Bookmark{position=place,facing=Quaternion.identity,torch=wantsTorch,pin=pinSan,
            stats=monitor,bodyHeight=Stand,route=path,sectors=stream,sanity=sanity};
        saved.sanity.Tick(inDepot?Sanity.Zone.Depot:Sanity.Zone.Hall,0,false);
        MoveObserver(saved);
        impact=next?1.12f:0;fade=next?.57f:1f;notice=5;
        if(practice)return;
        bool wrote=WriteCheckpoint();
        Caption((next?L("LEVEL 1   /   宜居地带 · "+District(),"LEVEL 1  /  "+District()):L("LEVEL 0   /   你又回来了","LEVEL 0   /   Again"))+
            (wrote?L("    ·    已存档","    /    Saved"):L("    ·    未存档","    /    Not saved")),5);
#endif
    }
    void TickJourney(float dt,bool use)
    {
        captionTime=Mathf.Max(0,captionTime-dt);fade=Mathf.Max(0,fade-1.55f*dt);
        ServiceTick(dt);if(Dead)return;
        if(inDepot)
        {
            rail.mute=muted;
            clockDeck+=dt;ironAt-=dt;
            if(ironAt<=0)
            {
                ironAt=UnityEngine.Random.Range(14f,34f);
                rail.transform.position=Yard+P(UnityEngine.Random.value<.5f?-5:5,3.65f,UnityEngine.Random.Range(-10,10));
                rail.pitch=.53f;rail.PlayOneShot(railKnock,hum*.51f);
            }
        }
        else {TickMirage(dt);EchoPass();}
        bool hall=!stream.Inside&&!inDepot&&!red.Inside&&!path.InSpur;
        if(hall)FindCrossing();
        bool vision=hall&&recording;
        if(red.Inside&&captionTime>0)captionTime=0;
        TuneWindow(vision,dt);
        Arrive(dt);
        if(Drinking){hold=scuff=0;usingSeam=true;Sip(dt);return;}
        usingSeam=false;
        bool pressed=use&&!panelKey;panelKey=use;
        if(red.Inside||motion.side||Dead||!motion.ground||fade>0){hold=scuff=0;return;}
        if(bagOpen||HandsBusy){hold=scuff=0;usingSeam=true;return;}
        if(ClueFocus(pressed)){hold=scuff=0;return;}
        if(LootFocus(pressed)){hold=scuff=0;usingSeam=true;return;}
        if(UsePanel(pressed)){scuff=0;return;}
        if(inDepot&&!drank&&Aligned(Supply,2.04f))
        {
            usingSeam=true;hold=0;
            if(pickBottle&&!awaitLoot&&PackOne(0,Supply)){drank=true;bottle.gameObject.SetActive(false);return;}
            if(!practice&&sanity.Points>=99.99){actionHint=L("G 收入挎包  ·  杏仁水   /   理智已满","Almond water / Already full");return;}
            actionHint=practice&&sanity.Points>=99.99?L("E  试饮杏仁水  /  理智已满","E   Sample water / SAN full"):
                L("E  饮用杏仁水   /   G  收入挎包","E   Almond water  /  Restore up to 35 SAN");
            if(use)
            {
                held.gameObject.SetActive(true);drinkTime=2.35f;
                bottle.SetParent(held,false);bottle.localPosition=Vector3.zero;bottle.localRotation=Quaternion.identity;
                actionHint=null;Sip(dt);
            }
            return;
        }
        if(hall&&actionHint==null){TouchPaper(dt,use);return;}
        scuff=0;
        if(inDepot&&Aligned(Shutter,2.25f)&&actionHint==null){
            usingSeam=true;
            if(pairRun){hold=0;actionHint=L("双人模式无法返回 Level 0","No return during co-op");return;}
            hold=use?Mathf.Clamp01(hold+dt/1.35f):0;
            actionHint=L("按住 E  反向切出到 Level 0","Hold E   Return to Level 0");
            if(hold>=1){crossing=Slip.None;ToDeck();}
        }
        else hold=0;
    }
    void JourneyHUD(float w,float h)
    {
        if(captionTime>0&&!practice)
        {
            Fill(w*.5f-312,98,624,43,new Color(.016f,.021f,.022f,.79f));
            TextAt(w*.5f-307,99,614,40,caption,19,Color.white,TextAnchor.MiddleCenter);
        }
        if(inDepot&&hold>0)
        {
            Fill(w*.5f-160,h-115,320,4,Color.black);
            Fill(w*.5f-160,h-115,320*hold,4,Amber);
        }
        if(fade+hold>0)Fill(0,0,w,h,new Color(.008f,.012f,.013f,Mathf.Max(fade,hold*hold*hold*.61f)));
    }

    AudioSource echoFoot;
    float silence;
    float repeatDelay=16,trailInterval=.42f,lastTime=-1,quiet,hauntAfter=22,vanish;
    int repeated,remaining;
    bool following;
    void BuildMirage()
    {
        rareRoom=NodeAt(art,"A different ceiling",Vector3.zero);
        for(int j=0;j<4;j++)
        {
            float x=(j-1.5f)*.19f;
            Part(rareRoom,stockPipe,lineMat,P(x,0,0),P(.48f,.97f,.48f),0,90);
            Slab(rareRoom,amberLamp,x,-.058f,.69f,.045f,.02f,.12f);
        }
        Batch(rareRoom);rareRoom.gameObject.SetActive(false);
    }
    void ChangeResidue()
    {
        if(!art||!homeArt)return;
        ClearApparition();
        homeArt.gameObject.SetActive(!stream.Inside&&!inDepot);
        rareRoom.gameObject.SetActive(false);
        if(!stream.Inside)return;
        Physics.SyncTransforms();
        var at=EndlessHall.Stage;
        var stressed=sanity.Points<27;
        bool rare=stream.Signature%29==0;
        if(!rare&&!(stressed&&stream.Signature%4==1))return;
        // Place only where a floor and a tall ceiling really exist.
        for(int i=0;i<10;i++)
        {
            var p=at+P((i*5+2)%11-5,1.58f,(i*3+1)%9-4);
            if(!Physics.Raycast(p,Vector3.up,out var top,4.2f)||top.distance<.95f||
               Physics.CheckBox(top.point-Vector3.up*.21f,P(.46f,.12f,1.04f)))continue;
            rareRoom.position=top.point-Vector3.up*.094f;rareRoom.gameObject.SetActive(true);
            if(rare)silence=3.3f;
            if(rare)Caption(L("这些管线，刚才还在墙的另一边。","These pipes were on the other side."));break;
        }
    }
    void ClearApparition()
    {
        Withdraw();
        if(echoFoot)echoFoot.Stop();
        silence=0;following=false;remaining=repeated=0;quiet=0;lastTime=-1;
    }
    void ShadowFootfall(bool running)
    {
        if(inDepot||practice||red.Inside||Dead||motion.side||steps.Length==0)return;
        if(!following&&repeatDelay<=0)
        {
            following=true;repeated=0;lastTime=-1;remaining=0;
        }
        if(!following)return;
        if(lastTime>=0&&Time.time-lastTime<1)trailInterval=Mathf.Clamp(Time.time-lastTime,.23f,.69f);
        else trailInterval=running?.25f:.41f;
        lastTime=Time.time;quiet=0;
        if(++repeated>=3)
        {
            remaining=2;EchoStep(.55f);
        }
    }
    void EchoStep(float volume)
    {
        if(muted||steps.Length==0)return;
        echoFoot.transform.position=transform.position-transform.forward*2.71f+transform.right*.62f+Vector3.up*.2f;
        echoFoot.pitch=.885f;
        echoFoot.PlayOneShot(steps[(lastStep+1)%steps.Length],volume*gait);
    }
    Vector3 inkAnchor,inkNormal;
    const float Duration=12.8f;
    bool PlaceMirage()
    {
        var e=eye.transform.position;
        // Require a single usable vertical patch, with room for both hands and the crown.
        for(int i=0;i<22;i++){
            float angle=(i%2==0?-1:1)*(9+(i/2)*3.1f);
            var axis=Quaternion.Euler(0,angle,0)*transform.forward;
            if(!Physics.Raycast(e,axis,out var h,18,~0,QueryTriggerInteraction.Ignore)||h.distance<4.5f||
                Mathf.Abs(h.normal.y)>.03f||Vector3.Dot(h.normal,-axis)<.52f)continue;
            Vector3 n=h.normal,across=Vector3.Cross(Vector3.up,n);
            if(!Physics.Raycast(h.point+n*.86f,Vector3.down,out var ground,2.9f)||ground.normal.y<.94f)continue;
            Vector3 bottom=h.point;bottom.y=ground.point.y+.014f;
            if((bottom-Seam).sqrMagnitude<6)continue;
            bool ok=true;
            for(int k=-1;k<=1;k+=2)for(int j=0;j<2;j++){
                var probe=bottom+across*k*1.01f+Vector3.up*(j==0?.2f:2.56f);
                if(!Physics.Raycast(probe+n*.16f,-n,out var wall,.25f)||wall.collider!=h.collider||Mathf.Abs(wall.distance-.16f)>.015f)ok=false;
            }
            if(!ok||Physics.CheckCapsule(bottom+n*.84f+Vector3.up*.47f,bottom+n*.84f+Vector3.up*2.13f,.415f))continue;
            WakeFibre(bottom,n,UnityEngine.Random.value<.52f);return true;
        }
        return false;
    }
    void Withdraw()
    {
        if(mirage)mirage.gameObject.SetActive(false);
        if(stainRoot)stainRoot.gameObject.SetActive(false);
    }

    void TickMirage(float dt)
    {
        if(practice||red.Inside||Dead||motion.side){ClearApparition();return;}
        if(muted)echoFoot.Stop();
        float stress=1-Mathf.Clamp01((float)sanity.Points/80);
        silence=Mathf.Max(0,silence-dt);
        repeatDelay-=dt;hauntAfter-=dt;
        if(following)
        {
            quiet+=dt;
            if(remaining>0&&quiet>=trailInterval*1.24f)
            {
                EchoStep(remaining==2?.73f:.51f);quiet-=trailInterval;
                if(--remaining==0){following=false;repeatDelay=UnityEngine.Random.Range(28,55)-stress*14;}
            }
            if(quiet>1.7f){following=false;repeatDelay=4;}
        }
        if(mirage.gameObject.activeSelf)
        {
            vanish-=dt;Flex(dt);
            if(vanish<=0)Withdraw();
        }
        else if(hauntAfter<=0)
            hauntAfter=PlaceMirage()?UnityEngine.Random.Range(48,87)-stress*27:4;
    }

    [Serializable] sealed class CrossingSave
    {
        public int version=3;
        public ShiftState stock;public bool off;
        public bool deck,drank,lamp,film;
        public Vector3 pos,returnTo;
        public float heading,pitch;
        public double san;
        public FoldPath route;
        public EndlessHall.Snapshot layout;
        public bool[] notes;
    }
#if UNITY_EDITOR
    string testPath;
#endif
    string CheckpointPath{
        get{
#if UNITY_EDITOR
            if(!string.IsNullOrEmpty(testPath))return testPath;
#endif
            // Old v1 saves can be mid-level. Never resume them, or a dead run's backup.
            return EntryPath;
        }
    }
    static bool forceFresh;
    bool HasCheckpoint=>!LanPair.Active&&!forceFresh&&System.IO.File.Exists(CheckpointPath);
    void DiscardEntry(){
        if(pairRun||LanPair.Active){deadClock=0;return;}
        forceFresh=true;deadClock=0;
        try{System.IO.File.Delete(CheckpointPath);}
        catch(Exception e){Debug.LogWarning("Clear entry: "+e.Message);}
    }
    void ResumeEntry(){
        if(!forceFresh&&HasCheckpoint&&ReadCheckpoint())return;
        if(inDepot){leaving=true;forceFresh=true;ReelTitle.Change(false);return;}
        // A new scene already has a Level 0 player, full stats and an empty pack.
        if(!forceFresh&&HasCheckpoint)PickSpawn();
        forceFresh=false;
        if(!WriteCheckpoint())Caption(L("未能保存层入口","Entry save failed"));
    }
    bool SafeLanding(Vector3 footPos)
    {
        return Physics.Raycast(footPos+Vector3.up*.21f,Vector3.down,out var hit,.42f,~0,QueryTriggerInteraction.Ignore)
             &&hit.normal.y>.78f&&Mathf.Abs(hit.point.y-footPos.y)<.12f
             &&!Physics.CheckCapsule(hit.point+Vector3.up*.312f,hit.point+Vector3.up*1.51f,.282f,~0,QueryTriggerInteraction.Ignore);
    }
    bool WriteCheckpoint()
    {
        if(pairRun||LanPair.Active)return false;
        // Only called at spawn and after a validated inter-level transition.
        if(Drinking||Dead||practice||red.Inside||path.InSpur||motion.side||body.height<Stand-.01f||sanity.Points<=0)return false;
        string file=CheckpointPath;
        var s=new CrossingSave{stock=shift,off=serviceOff,deck=inDepot,drank=drank,lamp=wantsTorch,film=recording,
            pos=transform.position,returnTo=homePoint,heading=transform.eulerAngles.y,pitch=pitch,
            san=sanity.Points,route=path,layout=stream.Capture(),notes=kit?.CopyNotes()};
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
            if(!shift.Sane())return false;
            string json=JsonUtility.ToJson(s);
            var check=JsonUtility.FromJson<CrossingSave>(json);
            if(check?.stock==null||!check.stock.Sane()||EndlessHall.Restore(check.layout)==null)return false;
            BackupEntryV2(file);
            System.IO.File.WriteAllText(file+".tmp",json);
            if(System.IO.File.Exists(file))System.IO.File.Replace(file+".tmp",file,null);
            else System.IO.File.Move(file+".tmp",file);
            return true;
        }
        catch(Exception e){Debug.LogWarning("Save: "+e.Message);return false;}
    }
    static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
    bool ReadCheckpoint()
    {
        if(practice||Dead||red.Inside||!HasCheckpoint)return false;
        string file=CheckpointPath;
        if(!System.IO.File.Exists(file))return false;
        CrossingSave s;
        try
        {
            if(new System.IO.FileInfo(file).Length>200000)return false;
            s=JsonUtility.FromJson<CrossingSave>(System.IO.File.ReadAllText(file));
        }
        catch(Exception e){Debug.LogWarning("Checkpoint: "+e.Message);return false;}
        if(s==null||(s.version!=2&&s.version!=3)||!(s.san>0&&s.san<=100)||!Finite(s.heading)||!Finite(s.pitch)
            ||!(s.pos.sqrMagnitude<400*400)||s.route.InSpur)return false;
        if(Application.isPlaying&&s.deck!=inDepot)return false;
        if(s.version==3&&(s.stock==null||s.stock.bag==null||s.stock.bag.Length!=6))return false;
        if(s.version==2&&s.stock==null)s.stock=new ShiftState{bag=new int[4]};
        if(!s.stock.Sane())return false;
        var sector=EndlessHall.Restore(s.layout);if(sector==null)return false;
        var delta=s.pos-(s.deck?Yard:sector.Inside?EndlessHall.Stage:Vector3.zero);
        if(Mathf.Abs(delta.y)>5||(s.deck?(!InsideDock(delta)||sector.Inside):
            (Mathf.Abs(delta.x)>(sector.Inside?20:41)||Mathf.Abs(delta.z)>(sector.Inside?26:21))))return false;
        bool wasDepot=inDepot;var old=stream;
        body.enabled=false;inDepot=s.deck;stream=sector;
        ShowWorld();ShowSector();Physics.SyncTransforms();
        if(!SafeLanding(s.pos))
        {
            stream=old;inDepot=wasDepot;ShowWorld();ShowSector();body.enabled=true;Physics.SyncTransforms();return false;
        }
        shift=s.stock??new ShiftState();serviceOff=s.off;rehearsing=false;ResetShiftView();
        drank=s.drank;bottle.gameObject.SetActive(inDepot&&!drank);homePoint=VerifiedReturn(s.returnTo);
        var b=new Bookmark{position=s.pos,facing=Quaternion.Euler(0,s.heading,0),
            pitch=Mathf.Clamp(s.pitch,-87,87),sectors=sector,torch=s.lamp,pin=pinSan,
            route=s.route,bodyHeight=Stand,recording=s.film};
        b.sanity.SetPoints(s.san);
        b.sanity.Tick(inDepot?Sanity.Zone.Depot:sector.Inside?sector.Region(s.pos,false):
            Sanity.Region(s.pos.x,s.pos.z,false,false),0,false);
        kit?.LoadNotes(s.notes);
        MoveObserver(b);fade=.65f;
        Caption(L("已读取存档  /  ","Loaded  /  ")+(inDepot?"Level 1":"Level 0"));
        return true;
    }

#if UNITY_EDITOR
    // Called only by the external batch harness. Neither the harness nor this method ships.
    void CheckCrossing()
    {
        void Require(bool ok,string label){if(!ok)throw new Exception("XCUT "+label);}
        void Pose(Vector3 at,float degrees)
        {
            body.enabled=false;transform.SetPositionAndRotation(at,Quaternion.Euler(0,degrees,0));
            motion=default;pitch=0;FitPosture(Stand,NormalR);body.enabled=true;Physics.SyncTransforms();
            for(int i=0;i<15;i++)AdvanceBody(.02f,Vector3.zero,false,false,false,false,0,0);
            Require(motion.ground,"ground "+at);
        }
        void Sim(int frames,bool held)
        {
            for(int j=0;j<frames;j++){actionHint=null;TickJourney(.02f,held);}
        }
        var root=System.IO.Path.Combine(Application.temporaryCachePath,"crossing-probe-"+Guid.NewGuid().ToString("N"));
        testPath=System.IO.Path.Combine(root,"slot.json");
        hallLight=new GameObject("Probe fill").AddComponent<Volume>();
        AudioSource Make()=>gameObject.AddComponent<AudioSource>();
        foot=Make();fabric=Make();breathing=Make();local=Make();bed=Make();
        steps=Resources.LoadAll<AudioClip>("Foley");muted=true;
        StartJourney();
        Debug.Log("XCUT model tri="+stockBox.triangles.Length/3+"/"+stockRack.triangles.Length/3+"/"+
            stockPipe.triangles.Length/3+"/"+stockValve.triangles.Length/3+" masks="+concrete.GetTexture("_MaskMap").width);
        bool found=false;
        foreach(var a in Starts)
        {
            Pose(P(a.x,.04f,a.y),a.z);
            if(PlaceMirage()){found=true;break;}
        }
        Require(found&&mirage.GetComponentsInChildren<Collider>().Length==0,"no entity collision");
        var oldCrown=fibres[8].localRotation;Flex(.73f);
        Require(Quaternion.Angle(oldCrown,fibres[8].localRotation)>3&&wireTris>10000&&vesselTris>4000,"asset movement");
        Debug.Log("XCUT cable tris="+wireTris+" vessel tris="+vesselTris+" crown motion degrees="+Quaternion.Angle(oldCrown,fibres[8].localRotation));
        float nearDepth=Vector3.Dot(mirage.position-inkAnchor,inkNormal);
        Vector3 fixedSize=mirage.localScale;
        bool emerged=false,returned=false;
        vanish=Duration-ghostClock;
        for(int step=0;step<610;step++){
            TickMirage(.02f);
            float depth=Vector3.Dot(mirage.position-inkAnchor,inkNormal);
            if(ghostClock<11.8f)Require(mirage.gameObject.activeSelf&&stainRoot.gameObject.activeSelf,"no pop");
            Require(mirage.localScale==fixedSize,"no shrink");
            if(depth>.72f)emerged=true;
            if(emerged&&depth<-.75f)returned=true;
        }
        Require(nearDepth<0&&emerged&&returned&&!mirage.gameObject.activeSelf&&!stainRoot.gameObject.activeSelf,"soak/release");
        Debug.Log("XTEST wall transfer 12.8s, emerged then buried, scale="+fixedSize.x+", residue off");
        repeatDelay=-1;for(int i=0;i<4;i++)ShadowFootfall(false);
        Require(remaining==2,"footstep memory");
        Sim(52,false);Require(remaining==0&&!following,"footstep tail");
        Debug.Log("XCUT mirage visible, non-solid, then gone; echo tail=2->0");
        Pose(P(3.9f,.04f,-8.73f),180);
        var e=eye.transform;
        Debug.Log("XCUT ray start="+e.position+" dir="+e.forward+" target="+Seam+" distance="+Vector3.Distance(Seam,e.position));
        foreach(var hit in Physics.RaycastAll(e.position,Seam-e.position,2))Debug.Log("XCUT ray "+hit.collider.name+" at "+hit.point);
        Require(Aligned(Seam,2.25f),"access from lobby");
        Sim(80,true);Require(!inDepot,"camera lock");recording=true;Sim(30,true);Sim(2,false);
        Require(!inDepot&&hold==0&&preview.gameObject.activeSelf,"release cancels");
        Require(membrane&&preview.localScale.x<.15f,"hairline only");

        Pose(P(3.9f,.04f,-8.73f),180);
        sanity.SetPoints(52);Sim(68,true);
        Require(inDepot&&HasCheckpoint&&Vector3.Distance(transform.position,Yard+P(0,0,-12.8f))<.15f,"entry");
        Debug.Log("XCUT V off blocked; V + E release cancels; 1.36s held -> Level 1 "+transform.position+" SAN="+sanity.Points);
        Require(!preview.gameObject.activeSelf&&impact>0,"transition camera shutdown");
        int free=0;
        body.enabled=false;
        for(float z=-13;z<14;z+=.2f)for(float x=-1;x<=1;x+=.5f)
        {Require(SafeLanding(Yard+P(x,.04f,z)),"main aisle "+x+","+z);free++;}
        body.enabled=true;
        Pose(Yard+P(0,.04f,-12.8f),0);
        for(int j=0;j<607;j++)AdvanceBody(.02f,Vector3.forward,false,false,false,false,0,0);
        Require((transform.position-Yard).z>12,"continuous walk");
        Debug.Log("XCUT continuous walk end="+transform.position+" clear samples="+free);
        Pose(Supply+P(0,-.96f,-1.15f),0);
        fade=0;Sim(1,true);Require(Drinking&&!drank&&sanity.Points==52&&!WriteCheckpoint(),"sip start");
        Sim(44,false);Require(!fibres[2].gameObject.activeSelf,"unsealed");
        Sim(76,false);Require(drank&&!Drinking&&Math.Abs(sanity.Points-87)<.001,"almond");
        Debug.Log("XCUT sip 2.35 s / cap removed before recovery, mid-sip save blocked");
        Sim(5,true);Require(sanity.Points==87&&drank,"one-shot");
        Require(ReadCheckpoint()&&inDepot&&!drank,"entry, not the sip");
        practice=true;Require(!WriteCheckpoint()&&!ReadCheckpoint(),"test isolation");practice=false;
        Debug.Log("XCUT supply not persisted during exploration");
        Pose(Yard+P(0,.04f,13.45f),0);fade=0;Sim(68,true);
        Require(!inDepot&&Mathf.Abs(transform.position.z+8.67f)<.1f,"reverse");
        Debug.Log("XCUT shutter -> Level 0 "+transform.position);
        System.IO.File.WriteAllText(testPath,"bad");
        Require(!ReadCheckpoint(),"do not restore older level on corrupt entry");
        var h=new EndlessHall(301);
        h.Exhibit(10);
        for(int j=0;j<490;j++)
        {
            h.Cross(EndlessHall.Stage,20,out _);
            var src=EndlessHall.Socket(true,0)+P(3.3f,0,.2f);
            Require(h.Cross(src,20,out _),"east edge");
        }
        var copy=EndlessHall.Restore(JsonUtility.FromJson<EndlessHall.Snapshot>(JsonUtility.ToJson(h.Capture())));
        Require(copy!=null&&copy.Kind==h.Kind&&copy.Cell==h.Cell&&copy.Turn==h.Turn&&copy.Changes==h.Changes,"seed history");
        Debug.Log("XCUT fallback=OK, 490 room crossings, remembered="+h.Capture().rooms.Length+" changes="+h.Changes);
    }
#endif

}

public sealed partial class HdrpWalk
{
    // The recorder sees a small fault in the paper, never the destination.
    Material membrane;
    float fieldStrength,phaseTime,impact,drinkTime;
    Shader optic;
    AudioClip drip,twist,swallow;
    AudioSource leak;
    static float Ease01(float t)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(t));
    float signalTarget,signalClock,scuff,approachSpeed;
    bool forwardIntent,rushing,clearPaper;
    readonly Transform[] wicks=new Transform[6];
    int lastMask=-1;
    int LiveMask=>practice||!Application.isPlaying?63:stream.ExitPair;
    void MakeWindow(){
        optic=Resources.Load<Shader>("Slit");
        membrane=Film("Emulsion / damaged register",1,2988);
        membrane.SetFloat("_Seed",3.47f);membrane.SetFloat("_Amount",.7f);
        preview=FilmPlane(art,membrane,Seam,P(.045f,1.19f,1),"Paper / split seam");
        preview.gameObject.SetActive(false);
        if(tape&&tape.sharedProfile&&tape.profile.TryGet<ChromaticAberration>(out var fringe))
            fringe.intensity.Override(.065f);
        leak=Channel("Pipe behind wallpaper",8);
        drip=Sound(0);twist=Sound(1);swallow=Sound(2);
        leak.clip=drip;leak.volume=0;leak.loop=true;
        for(int i=0;i<cuts.Length;i++){
            var root=wicks[i]=NodeAt(homeArt,"Wicking under skirting",cuts[i]+P(0,-1.18f,0));
            var dye=Keep(new Material(Resources.Load<Shader>("DockWater")){name="Damp / capillary",renderQueue=2973});
            dye.SetFloat("_Mode",4);dye.SetFloat("_Seed",1.42f+i*.374f);
            for(int j=0;j<3;j++){
                var mark=FilmPlane(root,dye,P(.12f*Mathf.Sin(i+j*2),.004f+j*.0008f,.31f+j*.48f),
                    P(.97f-j*.21f,1.27f-j*.18f,1),"Dark pile");
                mark.localRotation=Quaternion.Euler(90,(i%2==0?-1:1)*(j*11+3),0);
            }
            Scores(root,P(.08f,1.03f,.007f),.43f,173+i);
            var salt=Film("Salt at skirting",1,2976);
            salt.SetFloat("_Seed",17+i);salt.SetFloat("_Amount",.57f);salt.SetFloat("_Seconds",.04f);
            FilmPlane(root,salt,P(-.035f,.37f,.008f),P(.55f,.81f,1),"Tide line");
            root.gameObject.SetActive(false);
        }
        BuildRepetition();
    }
    void GatePower(bool on){
        if(!preview)return;
        if(preview.gameObject.activeSelf!=on)preview.gameObject.SetActive(on);
        if(!on){localGlow.enabled=false;if(leak.isPlaying)leak.Stop();}
    }
    void ResetTrace(){
        hold=fieldStrength=signalTarget=signalClock=scuff=approachSpeed=0;
        clearPaper=forwardIntent=rushing=false;lastMask=-1;
        GatePower(false);
    }
    // Two samples per sweep, not a continuous compass. An obstruction weakens
    // reception; interference from dry sites never imitates a close wet wall.
    bool PaperSight(int i){
        var from=eye.transform.position;var d=cuts[i]-from;
        int count=Physics.RaycastNonAlloc(from,d.normalized,sight,Mathf.Max(.001f,d.magnitude-.07f),~0,QueryTriggerInteraction.Ignore);
        if(count==sight.Length)return false;
        for(int k=0;k<count;k++)if(sight[k].collider!=body&&!sight[k].transform.IsChildOf(transform))return false;
        return true;
    }
    void FindCrossing(){
        int mask=LiveMask;
        if(lastMask!=mask){
            for(int i=0;i<cuts.Length;i++)wicks[i].gameObject.SetActive((mask&(1<<i))!=0);
            lastMask=mask;signalClock=0;
        }
        var e=eye.transform;float best=float.PositiveInfinity;int which=0;
        for(int i=0;i<cuts.Length;i++){
            if((mask&(1<<i))==0)continue;
            var v=e.position-cuts[i];float d=v.magnitude;
            float cost=d+(v.z<.05f?10:0);
            if(cost<best){best=cost;which=i;}
        }
        if(which!=nearCut){hold=scuff=signalClock=0;nearCut=which;}
        preview.position=cuts[which]+P(.01f,-.07f,.014f);
        leak.transform.position=cuts[which]+Vector3.forward*.05f;
        localGlow.transform.position=cuts[which]+P(.04f,-.48f,.55f);
    }
    void TuneWindow(bool vision,float dt){
        if(inDepot){fieldStrength=0;return;}
        phaseTime+=dt;
        if(stream.Inside||red.Inside||path.InSpur){
            GatePower(false);hold=scuff=fieldStrength=signalClock=signalTarget=0;clearPaper=false;return;
        }
        var e=eye.transform;
        var rel=e.position-cuts[nearCut];float dist=rel.magnitude;
        float aim=Vector3.Dot(e.forward,-rel.normalized);
        clearPaper=rel.z>.045f&&dist<3.6f&&PaperSight(nearCut);
        if(!vision){fieldStrength=signalTarget=signalClock=0;}
        else{
            if((signalClock-=dt)<=0){
                signalClock=.19f;
                float best=0;
                for(int i=0;i<cuts.Length;i++){
                    var r=e.position-cuts[i];float d=r.magnitude;
                    float range=13.5f+(i*7%5);
                    if(d>=range)continue;
                    float n=Mathf.Sin(phaseTime*2.1f+i*4.2f);
                    if((LiveMask&(1<<i))==0){
                        best=Mathf.Max(best,.27f*Ease01(1-d/6.4f)*(.83f+.17f*n));continue;
                    }
                    bool visible=i==nearCut&&d<3.6f?clearPaper:r.z>.045f&&PaperSight(i);
                    float strength=(1-Ease01((d-.75f)/(range-.75f)))*(visible?1:.28f);
                    strength*=.61f+.39f*Ease01(1-d/6.5f);
                    float angle=Vector3.Dot(e.forward,-r.normalized);
                    strength*=.68f+.32f*Ease01((angle+.43f)/1.27f);
                    strength*=.88f+.085f*n+.035f*Mathf.Sin(phaseTime*5.6f);
                    if(visible&&d<2.15f&&angle>.48f)strength=Mathf.Max(strength,.92f);
                    best=Mathf.Max(best,strength);
                }
                signalTarget=Mathf.Round(best*14f)/14f;
            }
            fieldStrength=Mathf.Lerp(fieldStrength,signalTarget,1-Mathf.Exp(-dt*5.1f));
        }
        bool close=clearPaper&&aim>.12f&&dist<2.75f;
        bool visibleSplit=close&&(vision||hold>.13f);
        if(preview.gameObject.activeSelf!=visibleSplit)preview.gameObject.SetActive(visibleSplit);
        if(visibleSplit){
            float pulse=.5f+.5f*Mathf.Sin(phaseTime*5+nearCut);
            preview.localScale=P(.034f+.013f*pulse+.082f*hold,1.21f+.34f*hold,1);
            membrane.SetFloat("_Amount",.58f+.12f*pulse+.29f*hold);
        }
        localGlow.enabled=close&&hold>.14f;
        if(localGlow.enabled)localGlow.intensity=hold*2.6f;
        if(clearPaper&&!muted){
            if(!leak.isPlaying&&Application.isPlaying)leak.Play();
            leak.volume=hum*(.09f+.59f*Ease01(1-dist/3.6f));
        }else if(leak.isPlaying)leak.Stop();
    }
    enum Slip { None,Press,Stumble,Fold }
    Slip crossing;
    void TouchPaper(float dt,bool use){
        var offset=transform.position-cuts[nearCut];
        bool toward=forwardIntent&&transform.forward.z<-.68f;
        bool faced=clearPaper&&Mathf.Abs(offset.x)<.75f&&offset.z>.04f&&offset.z<1.78f;
        // Retain deliberate REC + E as an alternative for accessibility.
        bool key=clearPaper&&recording&&use&&Aligned(cuts[nearCut],1.81f);
        bool moving=faced&&toward&&body.height>=Stand-.06f&&approachSpeed>.65f;
        bool push=faced&&toward&&offset.z<.79f;
        if(!faced&&!key){hold=scuff=0;return;}
        usingSeam=true;
        if(moving&&rushing&&approachSpeed>2.9f&&offset.z<=1.15f){
            crossing=Slip.Stumble;ToDeck();return;
        }
        // The outer wings fold after a short, uninterrupted approach. No key,
        // lens or random timeout. Merely standing there or strafing is safe.
        if(moving&&!use&&(nearCut==3||nearCut==4)){
            scuff+=approachSpeed*dt;
            if(scuff>.35f&&offset.z<1.02f){crossing=Slip.Fold;ToDeck();return;}
        }else scuff=0;
        if(!key&&!push){hold=0;return;}
        hold=Mathf.Clamp01(hold+dt/(push?1.05f:1.35f));
        if(hold>=1){crossing=Slip.Press;ToDeck();}
    }

    AudioClip Sound(int id)
    {
        int rate=32000;
        float[] a=new float[(int)(rate*(id==0?4.81f:id==1?.57f:1.12f))];
        var random=new System.Random(871+id);
        void Pulse(float start,float hz,float slide,float decay,float gain,float grit)
        {
            int offset=(int)(start*rate);
            float ph=0,hiss=0;
            for(int k=offset;k<a.Length;k++)
            {
                float t=(k-offset)/(float)rate;
                if(t*decay>8)break;
                ph+=6.2831853f*(hz+slide*Mathf.Exp(-t*23))/rate;
                hiss=.6f*hiss+.4f*((float)random.NextDouble()*2-1);
                a[k]+=gain*Mathf.Exp(-decay*t)*Mathf.Min(1,t*700)*(Mathf.Sin(ph)+grit*hiss);
            }
        }
        if(id==0)
        {
            foreach(float at in new[]{.35f,1.93f,2.13f,3.67f})
                for(int i=0;i<5;i++)Pulse(at+i*.079f,760+at*107,-360,14,.28f/(i+1),.11f);
        }
        else if(id==1)
        {
            for(int i=0;i<9;i++)Pulse(.025f*i,1640,140,75,.16f,2.2f);
            Pulse(.32f,1200,-220,22,.33f,.23f);Pulse(.34f,396,-180,53,.45f,.71f);
        }
        else for(int i=0;i<3;i++){Pulse(i*.31f,147+i*19,78,18,.43f,.39f);Pulse(i*.31f+.092f,292,-137,25,.24f,.36f);}
        var clip=Keep(AudioClip.Create("Afterimage / "+id,a.Length,1,rate,false));clip.SetData(a,0);return clip;
    }
    void Signal(float w,float h)
    {
        if(!recording||inDepot||red.Inside||stream.Inside||path.InSpur)return;
        float power=fieldStrength;
        for(int i=0;i<7;i++)
        {
            float f=(i+1f)/8;
            float height=3+i*1.45f;
            Fill(122+i*6,191-height,3,height,new Color(1,.96f,.84f,power>=f?.86f:.17f));
        }
        if(power<.32f)return;
        for(int i=0;i<6;i++)
        {
            float y=h*Mathf.Repeat(.085f*phaseTime+.211f*i+.003f*Mathf.Sin(i*28+phaseTime*17),1);
            float x=w*Mathf.Repeat(i*.271f+.16f*phaseTime,1);
            Fill(x,y,w*(.04f+.17f*power),i%2+1,new Color(.85f,.94f,1,.105f*power));
        }
    }
    void Arrive(float dt)
    {
        if(impact<=0||paused||Dead)return;
        impact=Mathf.Max(0,impact-dt);
        float t=1-impact/1.12f;
        float fall=Ease01(t/.27f)*(1-Ease01((t-.31f)/.69f));
        float rebound=.095f*Mathf.Sin(Mathf.Max(0,t-.25f)*18)*fall;
        var tr=eye.transform;
        tr.localPosition=P(.039f*fall,Mathf.Max(.52f,body.height-.16f-.772f*fall+rebound),.035f*fall);
        tr.localRotation=Quaternion.Euler(pitch+fall*23,0,-fall*12);
        if(impact>0&&impact<=.83f&&impact+dt>.83f&&!muted)foot.PlayOneShot(Sole(false),gait*.76f);
    }

    // Blender's split mesh groups are imported once. Split pivots keep the cap,
    // the liquid and the trailing strands independently movable.
    readonly Transform[] fibres=new Transform[10];
    readonly Vector3[] pin={Vector3.zero,Vector3.zero,P(0,.217f,0),P(0,1.17f,0),
        P(-.264f,1.901f,.012f),P(.264f,1.806f,-.09f),P(-.119f,1.17f,.01f),
        P(.119f,1.17f,.01f),P(.06f,2.01f,-.07f),P(0,1.9f,0)};
    static readonly Vector3 bottleSeat=P(6.6f,.881f,3.6f);
    Transform held,openingHand;
    int wireTris,vesselTris;
    void MakeProps()
    {
        threadInk=Film("Absorbing fibres",2,2986);
        mirage=NodeAt(art,"The Inductor / no collision",Vector3.zero);
        bottle=NodeAt(depot?depot:art,"Lot 07 / pharmacy",bottleSeat);
        if(!depot)bottle.gameObject.SetActive(false);
        bottle.localRotation=Quaternion.Euler(0,19,0);
        var label=Finish("Aged paper",RGB(.906f,.81f,.635f),.26f);
        var spring=Finish("Mineral / liquid",RGB(.645f,.694f,.452f),.7f);
        var glass=clearBottle=Film("Clear / waterline",4,3002);
        var beads=Keep(new Material(optic));beads.SetFloat("_Glass",2);beads.renderQueue=3001;
        var palette=new[]{glass,spring,label,Finish("Evergreen ink",RGB(.068f,.217f,.183f)),
            Finish("Rolled brass",RGB(.798f,.588f,.28f),.54f,.59f),Finish("Batch ink",RGB(.574f,.114f,.066f)),
            beads,Finish("Braid",RGB(.080f,.094f,.102f),.51f),
            Finish("Insulation",RGB(.14f,.15f,.161f),.71f,.21f),
            Finish("Copper",RGB(.42f,.24f,.119f),.52f,.68f),Finish("Rubber",RGB(.028f,.032f,.038f),.19f)};
        for(int j=0;j<fibres.Length;j++)
            fibres[j]=NodeAt(j<3?bottle:mirage,"pivot "+j,pin[j]);
        var data=Resources.Load<TextAsset>("Afterimage");
        if(!data)throw new Exception("Missing Blender export");
        using(var r=new System.IO.BinaryReader(new System.IO.MemoryStream(data.bytes)))
        {
            if(r.ReadInt32()!=0x54464952)throw new Exception("Wrong modelling pack");
            int blocks=r.ReadInt32();
            Vector3 Read3()=>P(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            for(int k=0;k<blocks;k++)
            {
                int group=r.ReadInt32(),key=r.ReadInt32(),count=r.ReadInt32();
                if(count<3||count>65535||group<0||group>=10||key<0||key>=palette.Length)throw new Exception("Mesh group");
                var verts=new Vector3[count];var normals=new Vector3[count];
                for(int j=0;j<count;j++){verts[j]=Read3()-pin[group];normals[j]=Read3();}
                // Reduce the opaque label height and separate the printed ink from its stock.
                if(group==0&&key>=2&&key<=5)
                    for(int j=0;j<count;j++)if(verts[j].y<.14f){
                        verts[j].y=.093f+(verts[j].y-.080f)*.498f;
                        if(key!=2){verts[j].x*=1.014f;verts[j].z*=1.014f;}
                    }
                int size=r.ReadInt32();if(size<3||size>300000||size%3!=0)throw new Exception("Mesh faces");
                var face=new int[size];for(int i=0;i<size;i++)face[i]=r.ReadUInt16();
                var mesh=Keep(new Mesh{name="Blender / "+group+" / "+key});
                mesh.vertices=verts;mesh.normals=normals;mesh.triangles=face;mesh.RecalculateBounds();
                var part=Part(fibres[group],mesh,group>=3?threadInk:palette[key],Vector3.zero,Vector3.one);
                if(group==1)part.GetComponent<Renderer>().enabled=false; // volume evaluated by the glass pass
                if(group>=3)wireTris+=size/3;else vesselTris+=size/3;
                if(group>=3||key==0||key==6)part.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
            }
            if(r.BaseStream.Position!=r.BaseStream.Length)throw new Exception("Unexpected trailing data");
        }
        mirage.gameObject.SetActive(false);
        held=NodeAt(eye.transform,"Support hand",Vector3.zero);
        FitPattern(held,3);
        openingHand=NodeAt(held,"Seal grip",Vector3.zero);FitPattern(openingHand,4);
        gripWrist=NodeAt(held,"Left floating bearing",Vector3.zero);
        capWrist=NodeAt(openingHand,"Right floating bearing",Vector3.zero);
        FitPattern(gripWrist,9);FitPattern(capWrist,10);
        freeCap=UnityEngine.Object.Instantiate(fibres[2],openingHand,false);
        freeCap.name="Detached / brass closure";freeCap.gameObject.SetActive(false);
        Waterline(0);LiftArms(0);
        openingHand.gameObject.SetActive(false);
        held.gameObject.SetActive(false);
    }
    bool Drinking=>drinkTime>0;
    void ResetBottle()
    {
        drinkTime=0;fromPack=false;openingHand.gameObject.SetActive(false);held.gameObject.SetActive(false);
        if(!depot){bottle.gameObject.SetActive(false);return;}
        bottle.SetParent(depot,false);bottle.localPosition=bottleSeat;
        bottle.localRotation=Quaternion.Euler(0,19,0);
        fibres[1].localScale=Vector3.one;fibres[1].localRotation=Quaternion.identity;
        fibres[2].gameObject.SetActive(true);fibres[2].localPosition=pin[2];fibres[2].localRotation=Quaternion.identity;
        Waterline(0);bottle.gameObject.SetActive(!drank);
    }
    void Sip(float dt)
    {
        if(!Drinking)return;
        if(!inDepot||Dead){ResetBottle();return;}
        float prior=2.35f-drinkTime;
        drinkTime=Mathf.Max(0,drinkTime-dt);
        float t=2.35f-drinkTime;
        float lift=Ease01(t/.43f),down=Ease01((t-1.73f)/.43f);
        float tip=Ease01((t-.94f)/.51f)*(1-down),away=Ease01((t-2.04f)/.31f);
        float screw=Ease01((t-.39f)/.44f);
        if(prior<.39f&&t>=.39f&&!muted)foot.PlayOneShot(twist,gait*.78f);
        if(prior<1.04f&&t>=1.04f&&!muted)foot.PlayOneShot(swallow,gait*.82f);
        float detach=Ease01((t-.71f)/.18f);
        float leave=Ease01((t-.8f)/.27f);
        float approach=1-Ease01((t-.20f)/.21f);
        fibres[2].localRotation=Quaternion.Euler(0,-360*screw,0);
        fibres[2].localPosition=pin[2]+P(.43f*leave,.006f*screw+.037f*detach-.088f*leave,-.054f*leave);
        bool released=screw>=.98f;
        fibres[2].gameObject.SetActive(!released);
        openingHand.gameObject.SetActive(t>.2f&&leave<.999f);
        openingHand.localPosition=fibres[2].localPosition+P(.395f*approach,.004f-.071f*approach,-.042f*approach);
        openingHand.localRotation=Quaternion.Euler(0,-13*Mathf.Sin(screw*9),-7*screw);
        freeCap.gameObject.SetActive(released&&leave<.98f);
        if(released)freeCap.SetPositionAndRotation(fibres[2].position,fibres[2].rotation);
        var raised=P(-.072f,-.131f,.361f);
        var sipPose=Quaternion.Euler(-98,-4,-4);
        var pivot=Vector3.Lerp(raised,P(.002f,-.083f,.05f)-sipPose*P(0,.228f,0),tip);
        held.localPosition=Vector3.Lerp(P(-.18f,-.49f,.397f),pivot,lift)+P(-.055f*away,-.41f*away,.016f*down);
        held.localRotation=Quaternion.Slerp(Quaternion.Euler(-4,-11,5),sipPose,tip);
        LiftArms(tip);Waterline(t);

        if(drinkTime<=0)
        {
            if(!fromPack)drank=true;fromPack=false;sanity.SetPoints(sanity.Points+35);shift.calm=20;notice=4;
            ResetBottle();Caption(L("瓶口还留着一丝苦杏仁的味道。","A faint trace of bitter almond."));
        }
    }
    Vector3 threadSide;
    float ghostClock,trail,drift;
    bool passing;
    void WakeFibre(Vector3 at,Vector3 axis,bool cross)
    {
        ghostClock=trail=0;inkAnchor=at;inkNormal=axis.normalized;
        threadSide=Vector3.Cross(Vector3.up,inkNormal);
        drift=UnityEngine.Random.value<.5f?-1:1;passing=cross;
        if(!stainRoot){
            ink=Film("Ink wick",1,2984);
            stainRoot=FilmPlane(art,ink,Vector3.zero,P(2.08f,2.66f,1),"Residual carbon");
        }
        stainRoot.SetPositionAndRotation(at+Vector3.up*1.326f+inkNormal*.009f,Quaternion.LookRotation(inkNormal));
        ink.SetFloat("_Seed",at.x+at.z);
        threadInk.SetVector("_Origin",inkAnchor);threadInk.SetVector("_Axis",inkNormal);
        mirage.rotation=Quaternion.LookRotation(inkNormal)*Quaternion.Euler(0,drift*16,0);
        mirage.localScale=Vector3.one*.974f;
        vanish=Duration;
        Flex(0);
        stainRoot.gameObject.SetActive(true);mirage.gameObject.SetActive(true);
    }
    void Flex(float dt)
    {
        ghostClock+=dt;float t=ghostClock;
        // The wall does not move. Different strands cross its physical plane at different times.
        float release=Ease01((t-1.18f)/3.43f),sink=Ease01((t-6.28f)/4.56f);
        float outOfWall=release*(1-sink);
        float snap=Ease01((t-.52f)/.18f)-Ease01((t-1.15f)/.37f)+Ease01((t-4.35f)/.44f)-Ease01((t-6.34f)/.74f);
        float gaitPhase=Mathf.Sin(t*3.37f)*(.09f+.46f*Mathf.Abs(Mathf.Sin(Mathf.PI*outOfWall)));
        float bend=4.5f*Mathf.Sin(t*2.44f)+10*snap;
        trail=Mathf.Lerp(trail,bend,1-Mathf.Exp(-dt*4.8f));
        float depth=Mathf.Lerp(-1.12f,.83f,outOfWall);
        mirage.position=inkAnchor+inkNormal*depth+threadSide*(outOfWall*drift*(passing?.245f:.06f)*Mathf.Sin(t*1.16f));
        float amount=Ease01(t/2.28f)*(1-Ease01((t-10.11f)/2.69f));
        ink.SetFloat("_Amount",amount);ink.SetFloat("_Seconds",outOfWall);
        for(int j=3;j<10;j++){
            float delay=(j==4||j==9)?.28f:j==5?.17f:j==8?.075f:0;
            float lag=delay*Mathf.Sin(sink*Mathf.PI);
            fibres[j].position=mirage.TransformPoint(pin[j])+inkNormal*lag;
        }

        fibres[3].localRotation=Quaternion.Euler(5,0,bend*.3f);
        fibres[4].localRotation=Quaternion.Euler(18*gaitPhase,-4,-7+trail);
        fibres[5].localRotation=Quaternion.Euler(-19*gaitPhase,2,5+trail*.63f);
        fibres[6].localRotation=Quaternion.Euler(-22*gaitPhase,0,1.4f);
        fibres[7].localRotation=Quaternion.Euler(22*gaitPhase,0,-1.9f);
        fibres[8].localRotation=Quaternion.Euler(8+5*Mathf.Sin(t*4),snap*35,2*bend);
        fibres[9].localRotation=Quaternion.Euler(12*gaitPhase,8*Mathf.Sin(t*3),-1.13f*trail);
    }

}

public sealed partial class HdrpWalk
{
    static readonly Vector3[] cuts={Seam,P(-5,1.18f,-10.16f),P(8,1.18f,1.84f),P(-24,1.18f,5.65f),P(23,1.18f,-11.96f),P(-8,1.18f,5.44f)};
    static Vector3 ReturnPoint(int i)=>P(cuts[i].x,.04f,cuts[i].z+1.49f);
    static Vector3 VerifiedReturn(Vector3 p){
        for(int i=0;i<cuts.Length;i++)if((ReturnPoint(i)-p).sqrMagnitude<.04f)return ReturnPoint(i);
        return ReturnPoint(0);
    }
    int nearCut;
    void Clues(){
        for(int i=1;i<cuts.Length;i++){
            Vector3 c=cuts[i]-Vector3.forward*.0117f;
            if(i==1||i==3)FitPattern(NodeAt(homeArt,"Lost print",c+P(-.53f,.2f,0)),5+i%3);
            if(i==2||i==4)Scores(homeArt,c+Vector3.up*.17f,.73f,723+i);
            if(i==3||i==5){
                var m=Film("Leaching",1,2970);m.SetFloat("_Seed",i*41);
                m.SetFloat("_Amount",.4f);m.SetFloat("_Seconds",.1f);
                FilmPlane(homeArt,m,c-P(0,.53f,-.001f),P(1.48f,1.53f,1),"Salt stain");
            }
        }
    }

    // Crossdock / industrial kit. Metres, common deck elevation; every collision
    // primitive is attached to the zone, never a mesh about to be batched.
    readonly Dictionary<string,List<(Mesh mesh,Material mat)>> dockParts=new Dictionary<string,List<(Mesh,Material)>>();
    readonly List<Light> dockLighting=new List<Light>();
    Material weathered,rust,ivory,dockWater;
    readonly List<AudioSource> plantSounds=new List<AudioSource>();
    void LoadDock()
    {
        using var reader=new System.IO.BinaryReader(new System.IO.MemoryStream(Resources.Load<TextAsset>("Crossdock").bytes));
        if(reader.ReadInt32()!=0x324b4443)throw new System.IO.InvalidDataException("Dock version");
        weathered=Finish("Board formed concrete",RGB(.77f,.81f,.82f),.22f);
        weathered.SetTexture("_BaseColorMap",ReadPhoto(reader,0));
        weathered.SetTexture("_NormalMap",ReadPhoto(reader,1));
        weathered.SetFloat("_NormalScale",.63f);
        weathered.EnableKeyword("_NORMALMAP");weathered.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
        var drum=Stock(reader,"Poly Haven / Barrel 02");
        int groups=reader.ReadInt32();
        if(groups!=27)throw new Exception("Kit materials");
        Material Map(string k){if(reader.ReadString()!=k)throw new Exception("Finish: "+k);return Stock(reader,"Poly Haven / "+k);}
        var metal=Map("iron");
        var timber=Map("wood");
        var dirt=Map("stone");
        Material Paint(string name,Color color,float gloss,float mt){
            var m=Keep(new Material(dirt){name=name});
            m.SetColor("_BaseColor",color);
            m.SetFloat("_MetallicRemapMin",mt);m.SetFloat("_MetallicRemapMax",mt);
            m.SetFloat("_SmoothnessRemapMin",gloss*.54f);m.SetFloat("_SmoothnessRemapMax",gloss);
            m.SetFloat("_NormalScale",.33f);return m;
        }
        rust=Paint("Worn signal lacquer",RGB(1.32f,.34f,.083f),.43f,.19f);
        honey=Paint("Ochre powder coat",RGB(1.53f,1.02f,.21f),.48f,.23f);
        gunmetal=Paint("Blued steel",RGB(.63f,.79f,.91f),.62f,.52f);
        patina=Paint("Enamel green",RGB(.23f,.58f,.55f),.46f,.12f);
        graphite=Paint("Cast chassis",RGB(.227f,.256f,.29f),.43f,.07f);
        ivory=Finish("Stencil",RGB(.98f,.948f,.801f),.33f);
        var colors=new List<Material>{graphite,honey,gunmetal,ivory,rust,timber,patina,tear,drum,metal,timber,dirt};
        for(int i=3;i<groups;i++){
            string label=reader.ReadString();var m=Stock(reader,"Poly Haven / "+label);m.enableInstancing=true;
            colors.Add(m);
        }
        shopFloor=Stone(dirt,9.31f,7.6f);
        overheadSteel=metal;
        int count=reader.ReadInt32();
        for(int i=0;i<count;i++){
            string k=reader.ReadString();int j=reader.ReadInt32();
            Mesh m=StockMesh(reader,"Dock / "+k);
            if(!dockParts.TryGetValue(k,out var set))dockParts[k]=set=new List<(Mesh,Material)>();
            set.Add((m,colors[j]));
        }
        if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new System.IO.InvalidDataException("Dock length");
    }
    void Fitting(Transform at,string k,Vector3 pos,float yaw=0,float size=1,Material paint=null)
    {
        propsPlaced++;
        foreach(var pair in dockParts[k]){
            Material mat=k=="BEAM"?pair.mat:paint??pair.mat;
            if(k=="BEAM"&&pair.mat==ivory)mat=paint??tube;
            if(k=="PUMP"&&pair.mat==gunmetal)mat=overheadSteel;
            Part(at,pair.mesh,mat,pos,Vector3.one*size,yaw);
        }
    }
    void Placard(Transform at,int key,float x,float y,float z,float yaw=0,float s=1)
    {
        var q=Quaternion.Euler(0,yaw,0);var pos=P(x,y,z);
        void Ink(Material paint,float dx,float dy,float dz,float w,float h,float depth)
            =>Part(at,brick,paint,pos+q*P(dx,dy,dz)*s,P(w,h,depth)*s,yaw);
        Ink(graphite,0,0,0,3.94f,.68f,.07f);
        Ink(key==3||key==13?rust:honey,-1.87f,0,-.04f,.115f,.68f,.022f);
        Ink(gunmetal,0,.33f,0,4,.041f,.115f);
        Fitting(at,"TXT"+key,pos+q*P(0,0,-.047f)*s,yaw,s);
    }
    Material Stone(Material basis,float u,float v)
    {
        var m=Keep(new Material(basis));m.SetTextureScale("_BaseColorMap",new Vector2(u,v));
        m.SetTextureScale("_NormalMap",new Vector2(u,v));return m;
    }
    void Overhead(Transform root,float x,float y,float z,bool warm=false,float cd=625,float range=11)
    {
        var light=warm?amberLamp:tube;
        Fitting(root,"BEAM",P(x,y,z),0,1,light);
        var l=Lamp(depot,P(x,y-.232f,z),cd,range, (Mathf.Abs(x-25)<.01f&&z==0)||(Mathf.Abs(x+33)<.01f&&z==29)||(x==33&&z==25),warm?RGB(1,.622f,.318f):RGB(.67f,.843f,1));
        dockLighting.Add(l);
    }
    void Wood(Transform t,float x,float z,int h=1){
        Fitting(t,"SKID",P(x,0,z));Shade(x,z,1.22f,1);
        for(int j=0;j<h;j++)Prop(t,stockBox,crateMat,P(x,.414f+j*.546f,z),P(1.076f,.542f,.817f),false);
        Solid(t,P(x,.07f+h*.273f,z),P(1.2f,.14f+h*.546f,1));
    }
    void Drum(Transform t,float x,float z){
        Shade(x,z,.67f,.67f);var pair=dockParts["DRUM"][0];Prop(t,pair.mesh,pair.mat,P(x,.447f,z),P(.61f,.894f,.61f));
    }
    void Stack(Transform t,float x,float z,int code)
    {
        var iron=code==1?patina:rust;
        Slab(t,concrete,x,2.35f,z,.84f,4.7f,.84f,true);
        Slab(t,iron,x,1.14f,z,.865f,1.83f,.865f);
        Slab(t,honey,x,2.04f,z,.889f,.088f,.889f);
        Slab(t,graphite,x,.164f,z,.91f,.325f,.91f,true);
        Slab(t,weathered,x,4.39f,z,1.4f,.61f,1.4f);
        for(int i=0;i<4;i++){
            float yaw=i*90;
            var off=Quaternion.Euler(0,yaw,0)*Vector3.back*.445f;
            Fitting(t,"TXT"+(code+15),P(x,1.52f,z)+off,yaw,1.37f);
        }
    }
    void Wing(Transform t,int side)
    {
        bool cargo=side>0;
        float x=side*33;
        var deck=cargo?shopFloor:Stone(concrete,12,9);var skin=Stone(weathered,11,1.15f);
        Slab(t,deck,x,-.112f,0,44,.224f,30,true);
        Slab(t,skin,x,4.8f,0,44,.2f,30,true);
        Slab(t,skin,x,2.35f,-15.1f,44,4.7f,.2f,true);
        Slab(t,skin,side*55.1f,2.35f,0,.2f,4.7f,30,true);
        foreach(int s in new[]{-1,1}){
            Slab(t,skin,x+s*12.5f,2.35f,15,19,4.7f,.2f,true);
            Slab(t,graphite,x+s*3.05f,1.98f,14.85f,.19f,3.96f,.35f);
            Slab(t,honey,x+s*3.05f,1.25f,14.85f,.22f,.24f,.39f);
            if(s==1)Slab(t,cargo?rust:patina,x,.88f,-14.974f,44,1.51f,.04f);
            if(s==1)Slab(t,cargo?rust:patina,side*54.97f,.88f,0,.03f,1.51f,30);
            Slab(t,honey,x+s*2.24f,.006f,0,.087f,.009f,29.7f);
            Slab(t,tear,x,.005f,s*2.35f,43.94f,.008f,.074f);
        }
        Slab(t,graphite,x,4.21f,15,6.18f,1f,.25f,true);
        Placard(t,cargo?4:3,x,4.15f,14.8f);
        Placard(t,0,side*11.21f,3.33f,0,-90*side);
        Placard(t,cargo?10:9,side*54.83f,2.19f,0,90*side,1.37f);
        Placard(t,cargo?2:1,x,2.53f,-14.87f,180,1.16f);
        for(int j=-2;j<=2;j++){
            float px=x+j*8;
            Slab(t,weathered,px,4.5f,0,.58f,.44f,30);
            foreach(float z in new[]{-10.5f,0,10.5f})Overhead(t,px,4,z,cargo?(j==1||z>9&&j<0):j==-2,740,11);
            if(j!=0)foreach(int s in new[]{-1,1})Stack(t,px,s*7.86f,cargo?2:1);
            Slab(t,graphite,px+3,.001f,0,.016f,.002f,30);
        }
        foreach(int sign in new[]{-1,1}){
            for(int i=0;i<22;i++)
                Part(t,stockPipe,lineMat,P(x-21+i*2,3.875f,sign*5.35f),P(1,1.02f,1),90,90);
            for(int i=0;i<8;i++)Slab(t,gunmetal,x-20+i*5.5f,4.22f,sign*5.35f,.043f,.86f,.071f);
            fanSites.Add((P(side*54.71f,2.73f,sign*10.4f),90*side,1));
        }
        foreach(int dir in new[]{-1,1})for(int i=0;i<6;i++){
            float px=x+dir*(2.75f+3.25f*i);
            Slab(t,honey,px,.007f,0,1.13f,.008f,.115f);
        }
        if(cargo){
            for(int i=0;i<6;i++){
                float px=new[]{16.4f,21.5f,28.2f,38.4f,45.3f,50.3f}[i];
                for(int j=0;j<2;j++){
                    var shelf=NodeAt(depot,"Rack "+i+"."+j,P(px,0,j==0?-8.65f:8.65f));
                    Fitting(shelf,"RACK",Vector3.zero);
                    int rack=i*2+j;
                    var rng=new System.Random(2099+332*rack);
                    for(int bay=0;bay<3;bay++)for(int level=0;level<3;level++){
                        float y=.234f+level*1.124f,z=(bay-1)*2.409f;
                        int style=rng.Next(11);
                        if(style==0||style==1&&level==2)continue;
                        float yy=y;
                        if(style==1||style==5){
                            Fitting(shelf,"SKID",P(0,y,z),0,.91f);yy+=.131f;
                        }
                        float bias=(float)rng.NextDouble()*.13f-.065f;
                        if(style==1||style==2){
                            Prop(shelf,stockBox,crateMat,P(bias,yy+.273f,z),P(1.024f,.545f,.768f),false);
                            if(level==0)Fitting(shelf,"case",P(0,yy+.548f,z),84);
                        }else if(style==3||style==4){
                            for(int row=0;row<(style==3?2:1);row++)
                                for(int n=0;n<3;n++)Fitting(shelf,"bag",P(bias,yy+n*.167f,z+row*.83f-.51f),88+rng.Next(-7,8),1.042f);
                        }else if(style==5||style==6){
                            Fitting(shelf,"bin",P(bias,yy,z),90+3*rack,1.29f);
                            if(style==6)Fitting(shelf,"box",P(.143f,yy,z+.746f),-5,1.13f);
                        }else if(style==7){
                            var drum=dockParts["DRUM"][0];
                            Prop(shelf,drum.mesh,drum.mat,P(.14f,yy+.43f,z-.39f),P(.59f,.86f,.59f),false);
                            Fitting(shelf,"box",P(-.23f,yy,z+.42f),85,1.46f);
                        }else{
                            for(int row=0;row<2;row++){
                                float scale=1.15f+.39f*(float)rng.NextDouble();
                                float slotX=row==0?-.21f:.18f,pz=z+(row==0?-.49f:.46f);
                                Fitting(shelf,"box",P(slotX,yy,pz),rng.Next(-11,11)+90*(rack%2),scale);
                                if(scale<1.39f&&style>8)Fitting(shelf,"box",P(slotX+.03f,yy+scale*.339f,pz+.03f),rng.Next(-9,10),scale*.92f);
                            }
                        }
                    }
                    Shade(px,j==0?-8.65f:8.65f,1.8f,7.94f);
                    Solid(shelf,P(0,1.77f,0),P(1.42f,3.54f,7.46f));Batch(shelf);RememberRow(shelf);
                }
            }
            dockLighting.Add(Lamp(depot,P(21.7f,2.7f,1.13f),167,6.9f,false,RGB(.94f,.744f,.423f)));
            Fitting(t,"FL",P(23,0,4.6f),-8);
            Solid(t,P(23,1.17f,4.77f),P(1.65f,2.34f,2.5f));
            Solid(t,P(23.21f,.11f,2.89f),P(.85f,.22f,1.37f));
            Wood(t,24.8f,3.73f,2);Wood(t,36.9f,-3.56f);Drum(t,38.3f,-3.62f);Drum(t,39.07f,-3.49f);
            Wood(t,52.8f,7.74f,3);Drum(t,28.3f,4.1f);
        }else{
            for(int j=-6;j<=6;j++){
                if(j==0)continue;
                foreach(int s in new[]{-1,1}){
                    float px=x+j*3.14f;
                    Slab(t,ivory,px,.0035f,9.25f*s,.081f,.006f,11.5f);
                    Fitting(t,"PARKSTOP",P(px+1.14f,0,12.63f*s));
                    Solid(t,P(px+1.14f,.09f,12.63f*s),P(1.59f,.18f,.26f));
                }
            }
            for(int k=0;k<3;k++){
                Wood(t,-48.6f+k*1.42f,5,k%2+1);Drum(t,-46.6f+k*.91f,-4.91f);
            }
            for(int k=0;k<3;k++){
                Fitting(t,"POST",P(-17.9f,0,3.3f+k*2.63f));
                Solid(t,P(-17.9f,.53f,3.3f+k*2.63f),P(.24f,1.06f,.24f));
            }
            Fitting(t,"FL",P(-17.9f,0,-8.42f),90);Solid(t,P(-17.9f,1.24f,-8.42f),P(2.46f,2.48f,1.53f));
        }
        StageBay(t,cargo);Batch(t);
    }
    Material shopFloor,overheadSteel,softOcclusion;
    int propsPlaced;
    void Shade(float x,float z,float w,float d){
        if(!softOcclusion){
            softOcclusion=Keep(new Material(Resources.Load<Shader>("DockWater")){name="Grounding / falloff",renderQueue=2976});
            softOcclusion.SetFloat("_Mode",1);
        }
        FilmPlane(depot,softOcclusion,P(x,.012f,z),P(w*1.36f,d*1.36f,1),"Contact").localRotation=Quaternion.Euler(90,0,0);
    }
    // Dimensions are from the complete evaluated Blender object, including hinged lids.
    readonly Dictionary<string,Bounds> sizes=new Dictionary<string,Bounds>();
    void Place(Transform room,string key,float x,float z,float yaw=0,float scale=1,float y=0,bool solid=true){
        if(!sizes.TryGetValue(key,out Bounds b)){
            var parts=dockParts[key];b=parts[0].mesh.bounds;
            for(int i=1;i<parts.Count;i++)b.Encapsulate(parts[i].mesh.bounds);
            sizes.Add(key,b);
        }
        Fitting(room,key,P(x,y,z),yaw,scale);
        if(solid){
            var support=NodeAt(room,key+" / collision",P(x,y,z));
            support.localRotation=Quaternion.Euler(0,yaw,0);Solid(support,b.center*scale,b.size*scale);
        }
        if(y<.04f&&b.size.y>.21f){
            var wide=Mathf.Abs(Mathf.Cos(yaw*Mathf.Deg2Rad));var cross=Mathf.Abs(Mathf.Sin(yaw*Mathf.Deg2Rad));
            Shade(x,z,scale*(wide*b.size.x+cross*b.size.z),scale*(cross*b.size.x+wide*b.size.z));
        }
    }
    void Accent(Transform room,float x,float z,float y,bool cold=false){
        Fitting(room,"lamp",P(x,y,z));
        dockLighting.Add(Lamp(depot,P(x,y-.21f,z-.18f),cold?187:148,6,false,cold?RGB(.54f,.72f,1):RGB(1,.578f,.236f)));
    }
    void StageBay(Transform t,bool freight){
        if(freight){
            Place(t,"cart",29.65f,-3.78f,-11);Place(t,"box",30.82f,-3.36f,-19,1.57f);
            Place(t,"wheels",36.8f,3.77f,-21);Place(t,"litter",36.03f,4.13f,67);
            Place(t,"red",39.5f,4.32f,18);Place(t,"bin",24.81f,4.77f,83);
            Place(t,"ladder",53.83f,-7.14f,91,1.26f);
            Place(t,"engine",21.6f,-3.44f,17,1.28f);Place(t,"bag",20.65f,-3.34f,87,1.23f);
            Place(t,"case",20.88f,-4.18f,-3,1.21f);
            Place(t,"chest",44.92f,3.59f,33,1.29f);
            Place(t,"litter",44.09f,3.81f,-11,1.16f);Place(t,"box",45.9f,3.61f,20);
            Place(t,"door",47.9f,-14.68f,180,1.296f,0,false);
            Place(t,"hose",42,-14.67f,180,1.29f,1.1f,false);
            Shade(23.04f,4.72f,1.82f,2.64f);
            Accent(t,23,2.96f,3.75f);
            Accent(t,45.1f,3.26f,3.89f,true);
        }else{
            Place(t,"cart",-38.3f,-3.99f,21);
            Place(t,"bin",-37.04f,-4.28f,-20,1.24f);
            Place(t,"door",-46.6f,-14.68f,180,1.47f,0,false);
            Place(t,"door",-41.65f,-14.68f,180,1.47f,0,false);
            Place(t,"wheels",-29.7f,5.86f,-71);
            Place(t,"bag",-28.22f,6.11f,1,1.18f);
            Place(t,"hose",-54.63f,-3.9f,-90,1.51f,1.03f,false);
            Place(t,"litter",-29.3f,6.78f,54);
            Place(t,"engine",-45.7f,9.17f,-42,1.36f);
            Hang(t,"switch",-40.98f,14.90f,0,1,1.17f);
            Place(t,"red",-24.8f,7.1f,30);
            Place(t,"sign",-35.6f,11.2f,18,1.27f);
            Shade(-17.9f,-8.42f,2.48f,1.5f);
            Accent(t,-40.4f,-4.26f,3.87f);
        }
    }

    // Dry deck surrounds a 26 x 18 m catchment. Ramps run south to north
    // and east to west; this is the same profile used by the wet-foot test.
    const float BasinBottom=-.78f, WaterY=-.27f, Run=4.8f;
    static float BasinBed(Vector3 d){
        if(d.z>43)return Platform(d.x);
        if(d.x<=-46||d.x>=-20||d.z<=19||d.z>=37)return 0;
        float f=1;
        if(Mathf.Abs(d.x+33)<3)f=Mathf.Min(f,(d.z-19)/Run);
        if(Mathf.Abs(d.z-31)<3)f=Mathf.Min(f,(-20-d.x)/Run);
        return BasinBottom*f;
    }
    static bool Flooded(Vector3 d)=>BasinBed(d)<WaterY-.004f;
    void MakeBasin(Transform t){
        // No hidden floor over the pool. The four coping strips stop at the rim.
        void Pad(float l,float r,float a,float b){
            var face=Stone(concrete,(r-l)/4,(b-a)/4);
            Slab(t,face,(l+r)*.5f,BasinBottom*.5f-.05f,(a+b)*.5f,r-l,-BasinBottom+.1f,b-a,true);
        }
        Pad(-55,-11,15,19);Pad(-55,-11,37,43);
        Pad(-55,-46,19,37);Pad(-20,-11,19,37);
        var bed=Stone(concrete,6.5f,4.5f);
        bed.SetColor("_BaseColor",RGB(.32f,.43f,.42f));
        Slab(t,bed,-33,BasinBottom-.12f,28,26,.24f,18,true);
        // Rust stained risers; the dark band follows the high water mark.
        void Edge(Vector3 origin,float yaw,float span,int rails){
            var edge=NodeAt(t,"Drain lip",origin);edge.localRotation=Quaternion.Euler(0,yaw,0);
            var wall=Stone(weathered,span/2,.46f);
            Slab(edge,wall,0,-.403f,.009f,span,.76f,.026f);
            Slab(edge,patina,0,WaterY-.013f,.024f,span,.146f,.013f);
            Slab(edge,graphite,0,-.035f,-.039f,span,.074f,.119f);
            Slab(edge,honey,0,.003f,-.182f,span,.006f,.083f);
            for(int k=0;k<rails;k++){
                float length=span/rails;
                Fitting(edge,"GUARD",P(-span*.5f+(k+.5f)*length,0,-.38f),0,length/3.32f);
            }
            Solid(edge,P(0,.47f,-.38f),P(span,.94f,.14f));
        }
        Edge(P(-41,0,19),0,10,3); Edge(P(-25,0,19),0,10,3);
        Edge(P(-33,0,37),180,26,8);
        Edge(P(-46,0,28),90,18,6);
        Edge(P(-20,0,23.5f),-90,9,3);Edge(P(-20,0,35.5f),-90,3,1);
        void Ramp(float x,float z,float yaw){
            var root=NodeAt(t,"Wet access",P(x,0,z));
            root.localRotation=Quaternion.Euler(0,yaw,0);
            var ramp=NodeAt(root,"Brushed concrete / 1:6",Vector3.zero);
            float slope=Mathf.Atan2(-BasinBottom,Run),len=Mathf.Sqrt(Run*Run+BasinBottom*BasinBottom);
            ramp.localRotation=Quaternion.Euler(slope*Mathf.Rad2Deg,0,0);
            Slab(ramp,Stone(concrete,1.65f,1.4f),0,-.085f,len*.5f,6,.17f,len,true);
            // The two verge curbs return down to the slab, closing side views of the ramp.
            foreach(int sign in new[]{-1,1}){
                Slab(ramp,weathered,sign*2.93f,-.391f,len*.5f,.14f,.89f,len,true);
                Slab(ramp,honey,sign*2.73f,.003f,len*.5f,.097f,.006f,len);
                for(int j=0;j<12;j++){
                    float v=.18f+.375f*j;
                    Slab(ramp,graphite,sign*2.04f,.004f,v,1.22f,.008f,.058f);
                }
                for(int j=0;j<2;j++){
                    Fitting(ramp,"GUARD",P(sign*2.93f,.055f,(j+.5f)*len*.5f),90,len/6.64f);
                }
                Solid(ramp,P(sign*2.93f,.44f,len*.5f),P(.163f,.795f,len));
            }
            for(int i=0;i<9;i++)Slab(root,honey,(i-4)*.65f,.004f,-.18f,.38f,.008f,.19f);
        }
        Ramp(-33,19,0);Ramp(-20,31,-90);
    }
    // The pivot of an opened electrical enclosure is not its mounting plane.
    // Fit the back of the complete mesh against the finish, not its hinge.
    readonly List<Vector3> panels=new List<Vector3>();
    readonly List<Light> maintenance=new List<Light>();
    Transform serviceRoom;
    bool serviceOff,restoreService,panelKey;
    void Hang(Transform parent,string id,float wallX,float wallZ,float yaw,float scale,float y,bool usable=false){
        var parts=dockParts[id];
        Bounds box=parts[0].mesh.bounds;
        for(int i=1;i<parts.Count;i++)box.Encapsulate(parts[i].mesh.bounds);
        var rot=Quaternion.Euler(0,yaw,0);
        var back=rot*Vector3.forward;
        Vector3 anchor=P(wallX,y,wallZ)-back*(box.max.z*scale-.0015f);
        Place(parent,id,anchor.x,anchor.z,yaw,scale,y,true);
        if(usable)panels.Add(Yard+anchor+rot*P(box.center.x*scale,box.size.y*.62f*scale,box.min.z*scale-.035f));
    }
    void ServicePower(bool off){
        serviceOff=off;
        bool lit=!off&&blackout<=0;
        foreach(var l in maintenance)l.enabled=lit;
        if(serviceRoom)foreach(var r in serviceRoom.GetComponentsInChildren<MeshRenderer>(true))
            if(r.sharedMaterial==tube||r.sharedMaterial==amberLamp)r.enabled=lit;
    }
    bool UsePanel(bool pressed){
        if(!inDepot)return false;
        foreach(var target in panels){
            if(!Aligned(target,2.16f))continue;
            if(pressed&&PairRequest(4,0,0,target-Yard))return true;
            usingSeam=true;hold=0;
            if(Has(CampNote|LogTape)&&!Has(Feed)){
                actionHint=L("E  接通 08 转运闸门应急电源","E  Energize gate 08");
                if(pressed){
                    shift.route|=Feed;shift.branch=blackout>0;serviceOff=false;
                    Distribute(blackout>0?0:6,true);GatePose();notice=8;HandEvent(2,target);
                    Toast(L("08 电源就绪  /  前往绿色指示灯","08 energized / find the green light"));
                }
                return true;
            }
            if(blackout>0){
                if(pressed&&!shift.branch){shift.branch=true;serviceOff=false;Distribute(0,true);HandEvent(2,target);}
                actionHint=shift.branch?L("05 维修区应急支路已接通","05 online"):L("E  接通维修区应急照明","E  Restore local power");
                return true;
            }
            if(pressed){ServicePower(!serviceOff);HandEvent(2,target);}
            actionHint=serviceOff?L("E  合闸  /  恢复维修区照明","E  Restore service lights")
                                 :L("E  断开  /  关闭维修区照明","E  Turn off service lights");
            return true;
        }
        return false;
    }
    static bool InsideDock(Vector3 d){
        if(d.z>43.08f)return d.z<65.94f&&Mathf.Abs(d.x)<54.86f;
        return Mathf.Abs(d.x)<=55.08f&&d.z>=-15.08f&&d.z<=43.08f&&
            (d.z<=15.15f||Mathf.Abs(d.x)>=10.9f||d.z>=26&&d.z<=36);
    }
    void NorthSide(int s)
    {
        bool wet=s<0;float x=s*33;
        var t=NodeAt(depot,wet?"04 | Sump":"05 | Maintenance",Vector3.zero);
        var deck=Stone(concrete,11,7);var skin=Stone(weathered,10,1);
        int lampStart=dockLighting.Count;
        if(wet)MakeBasin(t);
        else Slab(t,deck,x,-.115f,29,44,.23f,28,true);
        Slab(t,skin,x,4.8f,29,44,.2f,28,true);
        NorthOpenings(t,skin,wet);
        Slab(t,skin,s*55.1f,2.35f,29,.2f,4.7f,28,true);
        Slab(t,skin,s*11.06f,2.35f,20.5f,.12f,4.7f,11,true);
        Slab(t,skin,s*11.06f,2.35f,39.5f,.12f,4.7f,7,true);
        Slab(t,graphite,s*11.06f,4.1f,31,.12f,1.2f,10,true);

        Placard(t,wet?1:2,x,4.15f,15.21f,180);
        Placard(t,wet?11:12,wet?-38:33,2.42f,42.9f);
        Placard(t,5,s*11.19f,3.93f,31,-90*s);
        for(int i=-2;i<=2;i++){
            float px=x+8*i;
            Slab(t,weathered,px,4.51f,29,.52f,.39f,28);
            if(i!=0)foreach(int z in new[]{20,39})Stack(t,px,wet&&z==20?17.5f:z,wet?3:4);
            if(wet){
                foreach(float z in new[]{19f,29f,39f})Overhead(t,px,4,z,i==2||i==-2,650);
                for(int j=0;j<14;j++)Part(t,stockPipe,lineMat,P(px-1.31f,3.71f,16+2*j),Vector3.one,0,90);
                if(i==0)continue;
                for(int j=0;j<14;j++)if(BasinBed(P(px,0,16+2*j))==0&&((16+2*j)<19||(16+2*j)>37||i!=2))Slab(t,tear,px,.005f,16+2*j,.097f,.009f,.97f);
                Fitting(t,"PUMP",P(px+1.9f,.074f,40.7f));Solid(t,P(px+1.9f,.67f,40.7f),P(1.41f,1.31f,.88f));
            }
        }
        if(wet){
            var effect=Resources.Load<Shader>("DockWater");if(!effect||!effect.isSupported)throw new Exception("Water unsupported");
            dockWater=Keep(new Material(effect){name="04 | sump surface",renderQueue=2981});
            dockWater.SetVector("_Axis",Yard+P(-33,0,29));
            FilmPlane(depot,dockWater,P(-33,WaterY,28),P(26,18,1),"04 | flooding").localRotation=Quaternion.Euler(90,0,0);
            for(int j=0;j<4;j++){
                fanSites.Add((P(-47.8f+j*9,2.96f,42.82f),0,1));
                Drum(t,-50+j*.83f,28.6f+j*.3f);
            }
            Place(t,"sign",-30.23f,17.42f,-11,1.39f);
            Place(t,"sign",-17,30.1f,-85,1.29f);
            Place(t,"hose",-39,42.74f,0,1.63f,1.1f,false);
            Place(t,"ladder",-18.78f,42.6f,0,1.6f);
            Place(t,"litter",-38.23f,38.35f,120);
            Hang(t,"aux",-50.45f,42.95f,0,1.08f,.56f);
            Place(t,"engine",-51.4f,19.1f,31,1.57f);
            Accent(t,-44.22f,41.41f,3.93f);
            Placard(t,14,-26.5f,.67f,18.53f,0,.55f);
        }else{
            // Staggered baffles leave both through passages and two small rooms.
            var liner=Stone(weathered,4.3f,.87f);
            foreach(float px in new[]{16f,24f,30f,36f,43f,50f}){
                foreach(float z in new[]{21f,39f}){
                    Slab(t,liner,px,2.36f,z,.3f,4.72f,z<30?11.53f:7.8f,true);
                    Slab(t,patina,px,.68f,z,.343f,1.36f,z<30?11.53f:7.8f);
                    Slab(t,honey,px,1.41f,z,.353f,.065f,z<30?11.53f:7.8f);
                }
                Slab(t,graphite,px,2.18f,29,.65f,4.35f,.65f,true);
                Slab(t,rust,px,1.81f,29,.675f,.32f,.675f);
                for(int j=0;j<13;j++)
                    Part(t,stockPipe,lineMat,P(px+.6f,3.17f,17+j*2),P(1.2f,1,1.2f),0,90);
            }
            Slab(t,liner,33,3.88f,21,6,1.62f,11.6f,true);
            Slab(t,liner,33,3.88f,39,6,1.62f,7.8f,true);
            foreach(float px in new[]{13.7f,20f,27f,33f,39.46f,46.3f,52.75f}){
                foreach(float z in new[]{19.3f,25f,31,39f})Overhead(t,px,px==33&&z!=31?2.55f:3.52f,z,z==25||px==46.3f,z==31?422:298,7.7f);
                if(px!=20&&px<52)fanSites.Add((P(px,2.27f,42.86f),0,.74f));
            }
            for(int j=0;j<5;j++){
                float pz=17.35f+1.85f*j;
                Hang(t,"aux",35.8285f,pz,90,.86f,.50f,true);
                if(j%2==1)Hang(t,"switch",35.8285f,pz,90,1.12f,1.55f,true);
                Part(t,stockPipe,lineMat,P(30.42f,.87f,16.2f+j*2),Vector3.one,0,90);
                Part(t,stockPipe,lineMat,P(30.42f,1.65f,16.2f+j*2),Vector3.one,0,90);
            }
            Part(t,stockValve,valveMat,P(30.56f,1.31f,20.4f),Vector3.one,90);
            Placard(t,6,46.54f,2.81f,35.17f);

            Place(t,"chest",21.97f,40.04f,-20,1.35f);
            Place(t,"litter",22.82f,40.22f,49);
            Place(t,"red",18.03f,40.59f,22);
            Place(t,"wheels",28.42f,33.97f,7);
            Place(t,"hose",35.72f,38,90,1.32f,1.1f,false);
            Place(t,"case",37.17f,33.59f,-15);
            Place(t,"engine",37.4f,40.55f,-14,1.4f);
            Place(t,"bin",41.56f,35.4f,26);
            Hang(t,"switch",30.177f,25.65f,-90,1.21f,1.16f,true);
            Place(t,"ladder",24.75f,33.78f,29);
            Accent(t,21,40.91f,3.82f);

            for(int k=0;k<3;k++){
                Fitting(t,"PUMP",P(27,0,37.5f+1.91f*k));Solid(t,P(27,.64f,37.5f+1.91f*k),P(1.42f,1.28f,1));
                Prop(t,stockRack,rackMat,P(39.6f+1.4f*k,1.21f,42.22f),P(1.3f,2.42f,.57f));
                Drum(t,37.7f+.73f*k,36.14f);
            }
            dockLighting.Add(Lamp(depot,P(43.9f,2.5f,34.5f),402,7.2f,false,RGB(.83f,.72f,.57f)));
            Wood(t,51.48f,22.37f,2);Wood(t,28.2f,21,3);
            Place(t,"bed",48.52f,39.2f,0,1.07f);
            Fitting(t,"COT",P(48.52f,.428f,39.2f),0,1.04f);
            Place(t,"stool",46.36f,38,-12,1.1f);
            Place(t,"can",46.36f,38.02f,55,1.1f,.505f,false);
            Place(t,"can",47.71f,38.61f,38);
            Place(t,"litter",47.89f,41.88f,99);
            Place(t,"box",44.18f,40.87f,-26,1.45f);
            Place(t,"bag",44.93f,41.11f,52);
            Place(t,"rack",44.02f,38.5f,-90,1.3f);
            Place(t,"cart",46.17f,41.68f,-8);
            Place(t,"case",47.45f,38.91f,81);
            Place(t,"red",44.27f,36.14f,-80,1.18f);
            Accent(t,46.36f,37.97f,3.92f);
        }
        Batch(t);
        if(!wet){
            serviceRoom=t;
            for(int i=lampStart;i<dockLighting.Count;i++)maintenance.Add(dockLighting[i]);
        }
    }
    float homeFar;
    Volume dockFog;
    void BuildDock(){
        homeFar=eye.farClipPlane;
        dockFog=NodeAt(art,"Humidity / deck",Vector3.zero).gameObject.AddComponent<Volume>();
        dockFog.gameObject.layer=tape.gameObject.layer;
        dockFog.priority=16;dockFog.isGlobal=true;dockFog.weight=0;
        var fp=Keep(ScriptableObject.CreateInstance<VolumeProfile>());
        var fog=Keep(fp.Add<UnityEngine.Rendering.HighDefinition.Fog>());
        fog.enabled.Override(true);fog.enableVolumetricFog.Override(false);
        fog.colorMode.Override(FogColorMode.ConstantColor);fog.color.Override(RGB(.153f,.206f,.271f));
        fog.meanFreePath.Override(89);fog.baseHeight.Override(1.4f);fog.maximumHeight.Override(5.4f);
        dockFog.sharedProfile=fp;

        foreach(int s in new[]{-1,1}){
            Wing(NodeAt(depot,s<0?"02 | garage":"03 | freight",Vector3.zero),s);NorthSide(s);
            Placard(depot,s<0?1:2,10.95f*s,3.37f,0,90*s);
        }
        Placard(depot,8,0,3.95f,14.64f);
        Transform t=NodeAt(depot,"06 | relay tunnel",Vector3.zero);
        var floor=Stone(concrete,6.1f,3);var wet=Stone(weathered,5.67f,.84f);
        Slab(t,floor,0,-.11f,31,22,.22f,10,true);
        Slab(t,wet,0,3.64f,31,22.1f,.28f,10,true);
        foreach(int s in new[]{-1,1}){
            Slab(t,wet,0,1.75f,31+s*5.1f,22.18f,3.5f,.2f,true);
            for(int k=0;k<11;k++)Part(t,stockPipe,lineMat,P(-10+2*k,1.66f,31+s*4.47f),P(1.86f,1,1.86f),90,90);
            for(int k=0;k<5;k++){
                float x=-9.36f+k*4.68f;
                Slab(t,gunmetal,x,1.59f,31+s*3.24f,.224f,3.18f,.24f,true);
                Slab(t,patina,x,.72f,31+s*3.24f,.24f,1.44f,.25f);
                Slab(t,honey,x,1.44f,31+s*3.24f,.26f,.13f,.27f);
                if(s>0)Overhead(t,x,2.96f,31,k%2==1,312,7);
            }
            Placard(t,s>0?4:3,s*7.98f,2.37f,31,90*s,.81f);
            Slab(t,ivory,0,.003f,31+s*2.04f,21.96f,.006f,.079f);
        }
        Place(t,"cart",-1.03f,33.8f,8);
        Place(t,"case",.4f,33.34f,-12);
        Place(t,"red",6.88f,28.07f,-28);
        Place(t,"engine",-5.43f,28.4f,4,1.28f);
        Place(t,"stool",-4.38f,28.71f,-17);
        Place(t,"litter",8.41f,33.43f,52);
        Place(t,"sign",-7.62f,33.48f,-85);
        Batch(t);
        PlantAudio();
    }

    // Dynamic renderers in the folded library live beyond the baked probe hull.
    // Supply a private low-frequency irradiance lobe, never raise global exposure.
    Renderer[] coatReceivers;
    readonly SphericalHarmonicsL2[] coatProbe=new SphericalHarmonicsL2[1];
    MaterialPropertyBlock coatBlock;
    float bounceTime,irradiance;
    int bounceKind=-10;
    void Bounce(float dt){
        int zone=inDepot?16:stream.Inside?stream.Kind:-1;
        if(zone<0&&bounceKind<0)return;
        bounceTime-=dt;if(zone==bounceKind&&bounceTime>0)return;
        bool fresh=zone!=bounceKind;bounceKind=zone;bounceTime=.085f;
        if(coatBlock==null)coatBlock=new MaterialPropertyBlock();
        if(coatReceivers==null)coatReceivers=GetComponentsInChildren<Renderer>(true);
        if(zone>=0){
            Vector3 p=eye.transform.position;
            float power=0;Vector3 from=Vector3.up*.15f;
            if(inDepot){
                for(int i=0;i<coatPos.Length;i++){
                    var v=coatPos[i]-p;float q=v.sqrMagnitude;if(q>95)continue;
                    var lamp=dockLighting[i];if(!lamp||!lamp.enabled)continue;
                    float f=lamp.intensity*.0025f/(1+q*.27f);
                    power+=f;from+=f*v.normalized;
                }
            }else{
                foreach(var c in lights){
                    var v=c-p;float q=v.sqrMagnitude;if(q>90)continue;
                    float f=3.4f/(q+1.4f);
                    if(Physics.Linecast(p,c,~0,QueryTriggerInteraction.Ignore))f*=.21f;
                    power+=f;from+=v.normalized*f;
                }
            }
            float factor=Mathf.Clamp01(power*.76f);
            float target=blackout>0?.17f+factor*.89f:inDepot?(2.19f+factor*3.25f):zone==5?.12f+factor*1.1f:3.2f+factor*8.8f;
            irradiance=fresh?target:Mathf.Lerp(irradiance,target,.47f);
            var colour=inDepot?RGB(.57f,.72f,.96f):RGB(1,.78f,.435f);
            var sh=new SphericalHarmonicsL2();
            sh.AddAmbientLight(colour*(irradiance*.92f));
            sh.AddDirectionalLight((from.normalized+Vector3.up*.31f).normalized,colour,irradiance*.61f);
            coatProbe[0]=sh;
        }
        foreach(var r in coatReceivers){
            if(!r||(!(r is MeshRenderer)&&!(r is SkinnedMeshRenderer)))continue;
            if(zone<0){
                r.lightProbeUsage=LightProbeUsage.BlendProbes;r.SetPropertyBlock(null);
            }else{
                r.lightProbeUsage=LightProbeUsage.CustomProvided;
                coatBlock.Clear();coatBlock.CopySHCoefficientArraysFrom(coatProbe);r.SetPropertyBlock(coatBlock);
            }
        }
    }

    void PlantAudio(){
        // Integer cycle fans plus crossfaded filtered air: seamless at the loop point.
        for(int j=0;j<4;j++){
            const int rate=24000,n=rate*5;
            var a=new float[n+1200];var rng=new System.Random(480+j);
            double lo=0,hi=0,flow=0,hz=29+6*j;
            for(int i=0;i<a.Length;i++){
                double t=2*Math.PI*i/rate,raw=rng.NextDouble()*2-1;
                lo+=.038*(raw-lo);hi+=.29*(raw-hi);flow+=.003*(lo-flow);
                double drone=.113*Math.Sin(hz*t)+.059*Math.Sin((hz*2+.4)*t)+.021*Math.Sin(hz*4*t);
                double air=(j==2?.33:.084)*(hi-lo)+lo*.21+flow*.53;
                a[i]=(float)(air+(j==2?.21:.78)*drone*(1+.22*Math.Cos(1.4*t)));
            }
            for(int i=0;i<1200;i++)a[i]=Mathf.Lerp(a[i+n],a[i],i/1199f);
            Array.Resize(ref a,n);
            var clip=Keep(AudioClip.Create("Duct "+j,n,1,rate,false));clip.SetData(a,0);
            var center=new[]{P(-42,2,1),P(32,2,1),P(-33,1,28),P(32,2,30)}[j];
            var channel=Channel("Plant / "+j,26);channel.transform.position=Yard+center;channel.minDistance=3;
            channel.clip=clip;channel.loop=true;channel.volume=0;plantSounds.Add(channel);
        }
    }
    void ServiceTick(float dt){
        foreach(var src in plantSounds){
            if(!inDepot){if(src.isPlaying)src.Stop();continue;}
            src.volume=muted?0:hum*.68f*rotorSpeed;src.pitch=.43f+.57f*rotorSpeed;
            if(Application.isPlaying&&!src.isPlaying)src.Play();
        }
        if(!inDepot)return;
        NightTick(dt);
        if(dockWater){
            dockWater.SetFloat("_Charge",blackout>0?0:1);
            dockWater.SetVector("_Origin",eye.transform.position);
            Vector3 f=eye.transform.forward;
            dockWater.SetVector("_Beam",new Vector4(f.x,f.y,f.z,torch.enabled?1:0));
        }
        string district=District();
        if(district!=lastWard){
            if(lastWard!=null&&captionTime<=0&&!practice)Caption("LEVEL 1    /    "+district,2.3f);
            lastWard=district;
        }
        if(dripEmitter==null){
            dripEmitter=Channel("Pressure release",21);dripEmitter.transform.position=Yard+P(-33,1.1f,31);dripEmitter.loop=true;dripEmitter.clip=drip;
        }
        dripEmitter.volume=muted?0:hum*.72f;
        if(Application.isPlaying&&!dripEmitter.isPlaying)dripEmitter.Play();
    }
    string lastWard;
    AudioSource dripEmitter;
    float blackout;
    void SwitchDrill(bool dark){
        if(dark)DimGrid(true);else RestoreGrid();
    }

#if UNITY_EDITOR
    void DockChecks(){
        void Check(bool ok,string txt){if(!ok)throw new Exception("DockTest "+txt);}
        void Pose(Vector3 pos,float yaw){
            body.enabled=false;transform.SetPositionAndRotation(pos,Quaternion.Euler(0,yaw,0));
            motion=default;pitch=0;FitPosture(Stand,NormalR);body.enabled=true;Physics.SyncTransforms();
            for(int n=0;n<15;n++)AdvanceBody(.02f,Vector3.zero,false,false,false,false,0,0);
            HeadPose();Check(motion.ground,"ground "+pos);
        }
        void Step(int n,bool use){
            for(int j=0;j<n;j++){actionHint=null;TickJourney(.02f,use);}
        }
        testPath=System.IO.Path.Combine(Application.temporaryCachePath,"dock-test-"+Guid.NewGuid().ToString("N"),"check.json");
        muted=true;
        AudioSource Clip()=>gameObject.AddComponent<AudioSource>();
        foot=Clip();bed=Clip();local=Clip();fabric=Clip();breathing=Clip();steps=Resources.LoadAll<AudioClip>("Foley");
        var initialGate=gate;
        try{
            gate=default;gate.Submit("/xuchicken");gate.Submit("1919810");
            ShowWorld();Pose(P(3.9f,.04f,-8.67f),180);sanity.SetPoints(77);
            Vector3 origin=transform.position;int count=0;
            foreach(int id in new[]{0,1,2,3,4,5,6,7,15,16,60,61,62,63,64,65,
                20,21,22,23,24,25,26,27,28,29,30,31,32,33,34,35,40,41,42,43,44,45,46,47,48,49,50,51}){
                BeginPractice(id);
                Check(!blocked&&practice&&!WriteCheckpoint()&&!ReadCheckpoint(),"isolated destination "+id);
                Check(inDepot==(id>=40&&id<=51),"map "+id);
                if(id>=20&&id<36)Check(stream.Kind==id-20&&stream.Inside,"bay "+id);
                if(id==43){SwitchDrill(true);Check(!dockLighting[0].enabled,"out");ServiceTick(20);Check(dockLighting[0].enabled,"back");}
                count++;
            }
            ReturnToRun();
            Check(!practice&&!inDepot&&(transform.position-origin).magnitude<.002f&&Math.Abs(sanity.Points-77)<.02,"practice return");
            Debug.Log("XTEST dock F8 positions="+count+" isolated/restore; drill off/on");
            for(int i=0;i<cuts.Length;i++){
                Pose(ReturnPoint(i),180);recording=false;fade=0;Step(72,true);Check(!inDepot&&hold==0,"V required "+i);
                recording=true;Step(23,true);Step(1,false);
                Check(nearCut==i&&preview.gameObject.activeSelf&&hold==0,"preview and cancel "+i);
                Step(69,true);
                Check(inDepot&&Vector3.Distance(transform.position,Spot(i))<.12f,"arrive "+i);
                Check(ReadCheckpoint()&&inDepot&&Vector3.Distance(homePoint,ReturnPoint(i))<.02f,"checkpoint "+i);
                if(i==2){
                    BeginPractice(31);Check(practice&&!inDepot,"visit");ReturnToRun();Check(inDepot&&Vector3.Distance(transform.position,Spot(i))<.12f,"resume 1");
                }
                Pose(Yard+P(0,.04f,13.45f),0);fade=0;Step(69,true);
                Check(!inDepot&&Vector3.Distance(transform.position,ReturnPoint(i))<.12f,"back "+i);
                Debug.Log("XTEST dock trip "+i+" "+cuts[i]+" > "+Spot(i)+" > "+transform.position);
            }
            inDepot=true;ShowWorld();body.enabled=false;Physics.SyncTransforms();
            var points=new[]{P(0,.04f,1.45f),P(33,.04f,1.45f),P(33,.04f,31),P(-33,.04f,31),P(-33,.04f,1.45f),P(0,.04f,1.45f)};
            int samples=0;
            for(int i=1;i<points.Length;i++){
                Vector3 u=points[i-1],v=points[i];int n=Mathf.CeilToInt((u-v).magnitude*8);
                for(int j=0;j<=n;j++){
                    Vector3 p=Yard+Vector3.Lerp(u,v,(float)j/n);p.y+=BasinBed(p-Yard);
                    Check(SafeLanding(p),"clearance "+p);samples++;
                }
                Check(!Physics.CapsuleCast(Yard+u+Vector3.up*.29f,Yard+u+Vector3.up*1.47f,.27f,(v-u).normalized,(v-u).magnitude,~0,QueryTriggerInteraction.Ignore),"corridor "+v);
            }
            Pose(Yard+points[0],0);int frames=0;
            for(int i=1;i<points.Length;i++){
                for(int n=0;n<1850;n++){
                    var d=Yard+points[i]-transform.position;d.y=0;
                    if(d.magnitude<.06f)break;
                    AdvanceBody(.02f,d.normalized,false,false,false,false,0,0);
                    frames++;
                }
                Check(Vector3.Distance(Yard+points[i]+Vector3.up*BasinBed(points[i]),transform.position)<.15f,"walk "+i+" "+transform.position);
            }
            Debug.Log("XTEST dock continuous walk fixed .02s, frames="+frames+" end="+transform.position);
            Check(eye.farClipPlane>=125,"range");
            WaterStep(Yard+P(-34,0,25));Check(dockWater.GetVector("_Impulse").x== -34,"muted wave");
            Check(OnPuddle(Yard+P(-34,0,25))&&!OnPuddle(Yard+P(33,0,22)),"sump");
            foreach(int i in new[]{1,2,3,4,5,6,7,8,9,10,11}){
                Pose(Spot(i),stops[i].z);fade=0;Check(Vector3.Distance(transform.position,Spot(i))<.13f,"slot "+i);
            }
            Debug.Log("XTEST dock loop 191m capsule + ground="+samples+" locations=11 wet=OK voices="+plantSounds.Count+" kit="+dockParts.Count+" blenderPlacements="+propsPlaced);
        }finally{gate=initialGate;}
    }
#endif

}


// NIGHT SHIFT / NS03 contains props only. Three independent external GLB slots for actors.
public sealed partial class HdrpWalk
{
    sealed class Segment {
        public Skeleton motion; public string joint;public Vector3 pivot;
        public List<(Mesh,Material)> parts=new List<(Mesh,Material)>();
    }
    sealed class Puppet {
        public Skeleton motion;public Transform root;
        public readonly Dictionary<string,Transform> joints=new Dictionary<string,Transform>();
        public void Turn(string name,float x,float y=0,float z=0){
            if(joints.TryGetValue(name,out var joint))joint.localRotation=Quaternion.Euler(x,y,z);
        }
    }
    readonly Dictionary<string,List<Segment>> patterns=new Dictionary<string,List<Segment>>();
    readonly Dictionary<string,Material> inks=new Dictionary<string,Material>();
    void NightModels(bool carryOnly=false){
        using var r=new System.IO.BinaryReader(new System.IO.MemoryStream(Resources.Load<TextAsset>(carryOnly?"Carry":"NightShift").bytes));
        if(r.ReadInt32()!=0x3930534E)throw new Exception("Expected NS09");
        inks.Add("gauze",Stock(r,"SM_Bandage_01 / woven cotton"));
        {
            int count=r.ReadInt32();
            if(count<1||count>64)throw new Exception("Field stock materials");
            for(int i=0;i<count;i++){
                var name=r.ReadString();
                inks.Add(name,Stock(r,name));
            }
        }
        var palette=new Dictionary<string,Color>{
            {"tire",RGB(.042f,.045f,.055f)},{"vein",RGB(.105f,.023f,.021f)},{"gum",RGB(.29f,.079f,.037f)},
            {"bone",RGB(.95f,.74f,.47f)},{"ash",RGB(.24f,.24f,.21f)},{"linen",RGB(1,.91f,.67f)},
            {"lacquer",RGB(.17f,.42f,.39f)},{"flare",RGB(27.5f,2.43f,.048f)},{"opal",RGB(14.1f,19.75f,19.8f)},
            {"amber",RGB(1.4f,.64f,.041f)},{"dark",RGB(.062f,.085f,.094f)},{"brass",RGB(.83f,.46f,.13f)},
            {"steel",RGB(.61f,.7f,.78f)},{"oxide",RGB(1.06f,.117f,.042f)},{"hide",RGB(.52f,.371f,.20f)},
            {"ink",RGB(.053f,.112f,.166f)},{"graph",RGB(.132f,.149f,.153f)},{"tea",RGB(.078f,.29f,.18f)},{"tar",RGB(.004f,.006f,.008f)}
        };
        foreach(var swatch in palette){
            string id=swatch.Key;
            bool metal=id=="brass"||id=="steel"||id=="lacquer";
            bool lit=id=="opal"||id=="flare";
            var m=lit?Finish(id,swatch.Value,.51f,0,true):Keep(new Material(metal?gunmetal:carryOnly?graphite:rust));
            if(!lit){
                m.SetColor("_BaseColor",swatch.Value);
                m.SetFloat("_MetallicRemapMin",metal?.45f:0);m.SetFloat("_MetallicRemapMax",metal?.67f:.08f);
                m.SetFloat("_SmoothnessRemapMin",metal?.32f:.16f);
                m.SetFloat("_SmoothnessRemapMax",id=="tea"?.88f:id=="dark"||metal?.66f:.42f);
                m.SetFloat("_NormalScale",.24f);
            }
            m.name="Night | "+id;inks.Add(id,m);
        }
        int n=r.ReadInt32();
        for(int j=0;j<n;j++){
            string id=r.ReadString();
            if(!patterns.ContainsKey(id))patterns.Add(id,new List<Segment>());
            var s=new Segment{joint=r.ReadString(),pivot=P(r.ReadSingle(),r.ReadSingle(),r.ReadSingle())};
            int groups=r.ReadInt32();
            for(int k=0;k<groups;k++){
                string mat=r.ReadString();
                s.parts.Add((StockMesh(r,"NS / "+id+" / "+mat),inks[mat]));
            }
            patterns[id].Add(s);
        }
        if(carryOnly)return;
        ReadNorth(r);ReadReceiver(r);
        if(patterns.Count!=14||r.BaseStream.Position!=r.BaseStream.Length||
           !patterns.ContainsKey("groundCell")||!patterns.ContainsKey("groundTin"))
            throw new Exception("NightShift manifest");
    }
#pragma warning disable 0649
    // Runtime Level 1 slots. Only local, self-contained GLB 2 files. No scripts, external links or archive extraction.
    static readonly string[] species={"笑魇","猎犬","窃皮者"};
    readonly string[] slotNotice={"待放模型","待放模型","待放模型"};
    readonly bool[] available=new bool[3];
    [Serializable] sealed class Doc3{
        public View3[] bufferViews;public Field3[] accessors;public Data3[] meshes;public Node3[] nodes;
        public Material3[] materials;public Tex3[] textures;public Img3[] images;public Stage3[] scenes;public int scene; public Bind3[] skins; public Action3[] animations;
    }
    [Serializable] sealed class Stage3{public int[] nodes;}
    [Serializable] sealed class Node3{public string name;public int mesh;public int[] children;public float[] rotation,translation,scale,matrix;}
    [Serializable] sealed class View3{public int buffer,byteOffset,byteLength,byteStride;}
    [Serializable] sealed class Field3{public int bufferView,byteOffset,componentType,count;public string type;}
    [Serializable] sealed class Data3{public Tri3[] primitives;}
    [Serializable] sealed class Tri3{public Ref3 attributes;public int indices,material,mode;}
    [Serializable] sealed class Ref3{public int POSITION,NORMAL,TEXCOORD_0,JOINTS_0,WEIGHTS_0;}
    [Serializable] sealed class Img3{public int bufferView;public string mimeType;}
    [Serializable] sealed class Tex3{public int source;}
    [Serializable] sealed class Unit3{public int index;}
    [Serializable] sealed class Material3{public Coat3 pbrMetallicRoughness;public Unit3 normalTexture,emissiveTexture;public float[] emissiveFactor;}
    [Serializable] sealed class Coat3{public Unit3 baseColorTexture,metallicRoughnessTexture;public float[] baseColorFactor;}
    [Serializable] sealed class Bind3{public int[] joints;}
    [Serializable] sealed class Action3{public string name;public Curve3[] samplers;public Channel3[] channels;}
    [Serializable] sealed class Curve3{public int input,output;}
    [Serializable] sealed class Channel3{public int sampler;public Target3 target;}
    [Serializable] sealed class Target3{public int node;public string path;}
    // Baked 30 Hz in-place clips from Blender. Navigation owns horizontal travel.
    sealed class Take {
        public float duration; public int frames;
        public Quaternion[,] rot;public Vector3[,] pos;
    }
    sealed class Skeleton {
        public int[] joints;public Node3[] hierarchy;public Transform[] bones;
        public Vector3 scale,offset;public Quaternion facing;
        public Take[] clips=new Take[3];
        public float stride,breath,pace,run;
        public void Tick(float dt,float velocity){
            pace=Mathf.MoveTowards(pace,velocity>.03f?1:0,dt*7.5f);
            run=Mathf.MoveTowards(run,Mathf.InverseLerp(1.2f,2.65f,velocity),dt*6.2f);
            breath=Mathf.Repeat(breath+dt/clips[0].duration,1);
            float rate=Mathf.Lerp(1/clips[1].duration,1/clips[2].duration,run);
            stride=Mathf.Repeat(stride+dt*rate/1.5f*Mathf.Clamp(velocity/Mathf.Lerp(.96f,3.26f,run),.46f,1.38f),1);
            void Read(int id,int j,float phase,out Vector3 p,out Quaternion q){
                Take t=clips[id];float u=phase*(t.frames-1);
                int a=Math.Min(t.frames-2,(int)u);float f=u-a;
                q=Quaternion.Slerp(t.rot[a,j],t.rot[a+1,j],f);
                p=Vector3.Lerp(t.pos[a,j],t.pos[a+1,j],f);
            }
            for(int j=0;j<bones.Length;j++){
                if(pace==0||pace==1&&(run==1||run==0)){
                    Read(pace==0?0:run==1?2:1,j,pace==0?breath:stride,out var p,out var q);
                    bones[j].SetLocalPositionAndRotation(p,q);continue;
                }
                Read(0,j,breath,out var pi,out var qi);Read(1,j,stride,out var pw,out var qw);Read(2,j,stride,out var pr,out var qr);
                bones[j].SetLocalPositionAndRotation(Vector3.Lerp(pi,Vector3.Lerp(pw,pr,run),pace),Quaternion.Slerp(qi,Quaternion.Slerp(qw,qr,run),pace));
            }
        }
    }
    static Vector3 Rest3(Node3 n)=>n.translation!=null&&n.translation.Length==3?P(n.translation[0],n.translation[1],n.translation[2]):Vector3.zero;
    static Quaternion Rot3(Node3 n)=>n.rotation!=null&&n.rotation.Length==4?new Quaternion(n.rotation[0],n.rotation[1],n.rotation[2],n.rotation[3]).normalized:Quaternion.identity;
    void BindCast(Puppet actor,Segment seg){
        var anim=seg.motion;
        var root=NodeAt(actor.root,"Rig / baked",anim.offset);
        root.localScale=anim.scale;root.localRotation=anim.facing;
        var ids=anim.joints;var nodes=anim.hierarchy;
        var bones=anim.bones=new Transform[ids.Length];
        for(int j=0;j<ids.Length;j++)bones[j]=NodeAt(root,nodes[ids[j]].name,Vector3.zero);
        for(int j=0;j<ids.Length;j++){
            var n=nodes[ids[j]];
            if(n.children!=null)foreach(int child in n.children){
                int ix=Array.IndexOf(ids,child);
                if(ix>=0)bones[ix].SetParent(bones[j],false);
            }
            bones[j].SetLocalPositionAndRotation(Rest3(n),Rot3(n));
        }
        var bind=new Matrix4x4[bones.Length];
        for(int i=0;i<bind.Length;i++)bind[i]=bones[i].worldToLocalMatrix*actor.root.localToWorldMatrix;
        foreach(var part in seg.parts){
            var mesh=part.Item1;mesh.bindposes=bind;
            var skin=NodeAt(actor.root,mesh.name,Vector3.zero).gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.rootBone=actor.root;skin.bones=bones;skin.sharedMesh=mesh;skin.sharedMaterial=part.Item2;
            skin.localBounds=new Bounds(Vector3.up,Vector3.one*3.9f);skin.quality=SkinQuality.Bone4;
        }
        actor.motion=anim;anim.Tick(0,0);
    }
    static string SlotRoot(){
        if(Application.isEditor)return System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,"../../../../实体模型"));
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,"../../实体模型"));
    }
    void OpenActorSlot(int k,string folder){
        if(available[k])return;
        string file="";
        try{
            if(!System.IO.Directory.Exists(folder))return;
            var files=System.IO.Directory.GetFiles(folder,"*.glb");
            if(files.Length==0)return;
            if(files.Length!=1){slotNotice[k]="只留一个 GLB";return;}
            file=files[0];
            var length=new System.IO.FileInfo(file).Length;
            if(length<40||length>100663296)throw new Exception("GLB size (max 96 MiB)");
            var segment=LoadActorGLB(System.IO.File.ReadAllBytes(file),k,System.IO.File.Exists(System.IO.Path.Combine(folder,"转身.txt")));
            string id=new[]{"veil","hound","molt"}[k];
            var a=beasts[k];
            if(k==0){
                foreach(var piece in segment.parts)Part(a.rig.root,piece.Item1,piece.Item2,Vector3.zero,Vector3.one);
            }else if(segment.motion!=null)BindCast(a.rig,segment);
            else SkinActor(a.rig,segment,id);
            available[k]=true;slotNotice[k]="已加载";
            Debug.Log("Night slot "+species[k]+" OK "+file+" meshes="+segment.parts.Count);
        }catch(Exception e){
            slotNotice[k]="模型不可用";
            Debug.LogWarning("Night slot "+species[k]+" skipped "+file+" / "+e.Message);
        }
    }
    Segment LoadActorGLB(byte[] data,int kind,bool reverse){
        int I(int o)=>BitConverter.ToInt32(data,o);
        void Need(bool good,string msg){if(!good)throw new System.IO.InvalidDataException(msg);}
        int jsonSize=I(12);
        Need(I(0)==0x46546c67&&I(4)==2&&I(8)==data.Length&&I(16)==0x4e4f534a&&jsonSize>0&&jsonSize<=8388608&&jsonSize+28<data.Length,"GLB 2.0");
        int start=jsonSize+28;Need(I(start-4)==0x004e4942&&I(start-8)==data.Length-start,"embedded BIN");
        string js=System.Text.Encoding.UTF8.GetString(data,20,jsonSize);
        Need(!js.Contains("KHR_draco_mesh_compression")&&!js.Contains("EXT_meshopt_compression"),"disable Draco / meshopt before exporting");
        // JsonUtility defaults a missing integer to zero. Reserve zero for absent references.
        js=System.Text.RegularExpressions.Regex.Replace(js,"\"(POSITION|NORMAL|TEXCOORD_0|material|mesh|indices|bufferView|mode|index)\"\\s*:\\s*([0-9]+)",m=>"\""+m.Groups[1].Value+"\":"+checked(int.Parse(m.Groups[2].Value)+1));
        Doc3 doc=JsonUtility.FromJson<Doc3>(js);
        Need(doc.nodes.Length<=4096&&doc.meshes.Length<=256,"mesh count");
        View3 View(int idx){
            var v=doc.bufferViews[idx-1];Need(v.buffer==0&&v.byteOffset>=0&&v.byteLength>0&&(long)v.byteOffset+v.byteLength<=data.Length-start,"view bounds");return v;
        }
        int Base(Field3 f,int width,out int stride){
            var v=View(f.bufferView);stride=v.byteStride==0?width:v.byteStride;
            Need(f.count>0&&f.count<=1800000&&f.byteOffset>=0&&stride>=width&&stride<=256&&f.byteOffset+(long)(f.count-1)*stride+width<=v.byteLength,"accessor bounds");
            return start+v.byteOffset+f.byteOffset;
        }
        float F(int n){float f=BitConverter.ToSingle(data,n);Need(Mathf.Abs(f)<1e8f,"non-finite");return f;}
        Vector3[] Triples(int refId,int count){
            var f=doc.accessors[refId-1];Need(f.type=="VEC3"&&f.componentType==5126&&f.count==count,"float vec3");
            int o=Base(f,12,out var step);var vs=new Vector3[count];
            for(int i=0;i<count;i++,o+=step)vs[i]=P(F(o),F(o+4),F(o+8));return vs;
        }
        var mats=new Dictionary<int,Material>();var images=new Dictionary<(int,int),Texture2D>();
        int ram=0;
        Texture2D ReadMap(Unit3 tag,int type){
            if(images.TryGetValue((tag.index,type),out var tex))return tex;
            var img=doc.images[doc.textures[tag.index-1].source];var v=View(img.bufferView);
            Need(img.mimeType=="image/png"||img.mimeType=="image/jpeg","use embedded PNG/JPEG");
            Need(v.byteLength<16000000&&images.Count<48,"texture budget");
            int w=0,h=0,p=start+v.byteOffset,end=p+v.byteLength;
            int U16(int q)=>data[q]*256+data[q+1];
            if(img.mimeType=="image/png"&&v.byteLength>=24){
                Need(U16(p+16)==0&&U16(p+20)==0,"PNG size");w=U16(p+18);h=U16(p+22);
            }else{
                for(int q=p+2;q+9<end&&data[q]==255;){
                    int marker=data[q+1];if(marker>=192&&marker<=195){h=U16(q+5);w=U16(q+7);break;}
                    int skip=U16(q+2);if(skip<2)break;q+=2+skip;
                }
            }
            Need(w>0&&h>0&&w<=8192&&h<=8192&&(ram+=w*h)<=50331648,"texture dimensions");
            using var stream=new System.IO.MemoryStream(v.byteLength+4);
            using var wr=new System.IO.BinaryWriter(stream);wr.Write(v.byteLength);wr.Write(data,p,v.byteLength);stream.Position=0;
            using var rd=new System.IO.BinaryReader(stream);tex=ReadPhoto(rd,type);images.Add((tag.index,type),tex);return tex;
        }
        Material Dress(int refId){
            if(mats.TryGetValue(refId,out var old))return old;
            Material3 src=refId==0?null:doc.materials[refId-1];var pbr=src?.pbrMetallicRoughness;
            var a=pbr?.baseColorFactor;
            var mat=Finish("External / "+species[kind],a!=null&&a.Length>=3?RGB(a[0],a[1],a[2]):Color.white,.32f);
            if(pbr?.baseColorTexture?.index>0)mat.SetTexture("_BaseColorMap",ReadMap(pbr.baseColorTexture,0));
            if(src?.normalTexture?.index>0){
                mat.SetTexture("_NormalMap",ReadMap(src.normalTexture,1));mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");mat.EnableKeyword("_NORMALMAP");mat.SetFloat("_NormalScale",.8f);
            }
            if(pbr?.metallicRoughnessTexture?.index>0){
                mat.SetTexture("_MaskMap",ReadMap(pbr.metallicRoughnessTexture,2));mat.EnableKeyword("_MASKMAP");
                mat.SetFloat("_SmoothnessRemapMin",.08f);mat.SetFloat("_SmoothnessRemapMax",.72f);mat.SetFloat("_MetallicRemapMax",.62f);
            }
            if(src?.emissiveFactor!=null&&src.emissiveFactor.Length==3){
                var e=src.emissiveFactor;mat.SetColor("_EmissiveColor",RGB(e[0],e[1],e[2])*(kind==0?20:3));
                if(src.emissiveTexture?.index>0){mat.SetTexture("_EmissiveColorMap",ReadMap(src.emissiveTexture,0));mat.EnableKeyword("_EMISSIVE_COLOR_MAP");}
            }
            mats.Add(refId,mat);return mat;
        }
        var seg=new Segment{joint="external"};
        bool native=kind!=0&&doc.skins!=null&&doc.skins.Length==1&&doc.animations!=null&&doc.animations.Length==3&&Array.Exists(doc.nodes,n=>n.name=="CrossdockRig");
        if(native){
            var ids=doc.skins[0].joints;Need(ids.Length>=2&&ids.Length<=128,"joint budget");
            var anim=seg.motion=new Skeleton{joints=ids,hierarchy=doc.nodes};
            foreach(var clip in doc.animations){
                int bank=Array.IndexOf(new[]{"Idle","Walk","Run"},clip.name);
                Need(bank>=0&&anim.clips[bank]==null,"clip name");
                int frames=2;
                foreach(var ch in clip.channels)frames=Math.Max(frames,doc.accessors[clip.samplers[ch.sampler].output].count);
                Need(frames<=301,"clip length");
                var t=anim.clips[bank]=new Take{duration=(frames-1)/30f,frames=frames,rot=new Quaternion[frames,ids.Length],pos=new Vector3[frames,ids.Length]};
                for(int i=0;i<frames;i++)for(int j=0;j<ids.Length;j++){
                    t.rot[i,j]=Rot3(doc.nodes[ids[j]]);t.pos[i,j]=Rest3(doc.nodes[ids[j]]);
                }
                foreach(var ch in clip.channels){
                    var target=ch.target;int j=Array.IndexOf(ids,target.node);
                    if(j<0||target.path=="scale")continue;
                    bool spin=target.path=="rotation";
                    var f=doc.accessors[clip.samplers[ch.sampler].output];
                    Need(f.componentType==5126&&(f.type==(spin?"VEC4":"VEC3"))&&(f.count==frames||f.count<=2),"baked samples");
                    int o=Base(f,spin?16:12,out var step);
                    for(int i=0;i<frames;i++){
                        int q=o+(f.count==frames?i:0)*step;
                        if(spin)t.rot[i,j]=new Quaternion(F(q),F(q+4),F(q+8),F(q+12)).normalized;
                        else t.pos[i,j]=P(F(q),F(q+4),F(q+8));
                    }
                }
            }
        }
        void AssignBones(Mesh mesh,Ref3 attr,int count){
            var ji=doc.accessors[attr.JOINTS_0];var wt=doc.accessors[attr.WEIGHTS_0];
            Need(ji.count==count&&wt.count==count&&ji.type=="VEC4"&&wt.type=="VEC4"&&wt.componentType==5126&&ji.componentType==5121,"joint/weight format");
            int a=Base(ji,4,out var sj),b=Base(wt,16,out var sw);var weights=new BoneWeight[count];
            for(int v=0;v<count;v++,a+=sj,b+=sw){
                for(int p=0;p<4;p++)Need(data[a+p]<seg.motion.joints.Length,"joint index");
                float x=F(b),y=F(b+4),z=F(b+8),w=F(b+12),sum=x+y+z+w;
                Need(sum>.001f,"empty weights");
                weights[v]=new BoneWeight{boneIndex0=data[a],boneIndex1=data[a+1],boneIndex2=data[a+2],boneIndex3=data[a+3],weight0=x/sum,weight1=y/sum,weight2=z/sum,weight3=w/sum};
            }
            mesh.boneWeights=weights;
        }
        Bounds limits=default;int total=0,faces=0;
        var used=new HashSet<int>();
        void Visit(int index,Matrix4x4 parent,int depth){
            Need(depth<=80&&used.Add(index),"cyclic or duplicate node");
            var node=doc.nodes[index];
            Vector3 From(float[] a,Vector3 fallback)=>a!=null&&a.Length==3?P(a[0],a[1],a[2]):fallback;
            var q=node.rotation;var m=Matrix4x4.TRS(From(node.translation,Vector3.zero),q!=null&&q.Length==4?new Quaternion(q[0],q[1],q[2],q[3]).normalized:Quaternion.identity,From(node.scale,Vector3.one));
            if(node.matrix!=null&&node.matrix.Length==16)for(int j=0;j<16;j++)m[j]=node.matrix[j];
            m=parent*m;var im=m.inverse.transpose;
            if(node.children!=null)foreach(var c in node.children)Visit(c,m,depth+1);
            if(node.mesh==0)return;
            foreach(var primitive in doc.meshes[node.mesh-1].primitives){
                if(primitive.mode!=0&&primitive.mode!=5)continue;
                var attr=primitive.attributes;int count=doc.accessors[attr.POSITION-1].count;
                Need(count>=3&&(total+=count)<=420000&&seg.parts.Count<150,"vertex budget");
                var v=Triples(attr.POSITION,count);var uv=new Vector2[count];
                if(attr.TEXCOORD_0!=0){
                    var f=doc.accessors[attr.TEXCOORD_0-1];Need(f.count==count&&f.type=="VEC2"&&f.componentType==5126,"float UV0");
                    int off=Base(f,8,out var stride);for(int j=0;j<count;j++,off+=stride)uv[j]=new Vector2(F(off),1-F(off+4));
                }
                var normals=attr.NORMAL==0?null:Triples(attr.NORMAL,count);
                for(int j=0;j<count;j++){
                    v[j]=m.MultiplyPoint3x4(v[j]);Need(v[j].sqrMagnitude<1e15f,"transform");
                    if(normals!=null)normals[j]=im.MultiplyVector(normals[j]).normalized;
                    if(seg.parts.Count==0&&j==0)limits=new Bounds(v[j],Vector3.zero);else limits.Encapsulate(v[j]);
                }
                int[] ix;
                if(primitive.indices==0){ix=new int[count];for(int j=0;j<count;j++)ix[j]=j;}
                else{
                    var f=doc.accessors[primitive.indices-1];
                    int bytes=f.componentType==5125?4:f.componentType==5123?2:f.componentType==5121?1:0;
                    Need(bytes>0&&f.type=="SCALAR","index type");
                    int pos=Base(f,bytes,out var stride);ix=new int[f.count];
                    for(int j=0;j<ix.Length;j++,pos+=stride){
                        int z=bytes==4?I(pos):bytes==2?BitConverter.ToUInt16(data,pos):data[pos];
                        Need(z>=0&&z<count,"triangle index");ix[j]=z;
                    }
                }
                Need(ix.Length>=3&&ix.Length%3==0&&(faces+=ix.Length/3)<=600000,"triangle budget");
                if(m.determinant<0)for(int j=0;j<ix.Length;j+=3){int tmp=ix[j];ix[j]=ix[j+1];ix[j+1]=tmp;}
                var mesh=Keep(new Mesh{name="GLB / "+species[kind],indexFormat=count>=65535?IndexFormat.UInt32:IndexFormat.UInt16});
                mesh.vertices=v;mesh.triangles=ix;mesh.uv=uv;if(normals!=null)mesh.normals=normals;else mesh.RecalculateNormals();
                if(native)AssignBones(mesh,attr,count);
                seg.parts.Add((mesh,Dress(primitive.material)));
            }
        }
        var basis=Matrix4x4.Rotate(Quaternion.Euler(0,reverse?180:0,0));
        if(doc.scenes!=null&&doc.scenes.Length>0)foreach(int i in doc.scenes[doc.scene].nodes)Visit(i,basis,0);
        else{
            var children=new HashSet<int>();foreach(var n in doc.nodes)if(n.children!=null)foreach(int c in n.children)children.Add(c);
            for(int i=0;i<doc.nodes.Length;i++)if(!children.Contains(i))Visit(i,basis,0);
        }
        Need(seg.parts.Count>0&&limits.size.y>.00001f,"empty model");
        var basePoint=P(limits.center.x,limits.min.y,limits.center.z);
        float scale=(kind==0?.42f:kind==1?1.17f:1.88f)/limits.size.y;
        if(kind==0)basePoint.y-=(1.57f/1.5f-.21f)/scale;
        if(native){seg.motion.offset=-basePoint*scale;seg.motion.scale=Vector3.one*scale;seg.motion.facing=basis.rotation;}
        Need(limits.size.magnitude*scale<15,"unusual proportions");
        foreach(var piece in seg.parts){
            var mesh=piece.Item1;var v=mesh.vertices;for(int i=0;i<v.Length;i++)v[i]=(v[i]-basePoint)*scale;
            mesh.vertices=v;mesh.RecalculateBounds();mesh.RecalculateTangents();
        }
        return seg;
    }

#pragma warning restore 0649
    // External GLB imports are static. Bind continuous geometry without cutting the shoulders or jaw.
    void SkinActor(Puppet o,Segment s,string id){
        bool crawl=id=="hound";
        float h=crawl?1.17f:id=="veil"?2.18f:1.88f;
        float neck=crawl?.35f:id=="veil"?.139f:0;
        var bones=new Transform[6];bones[0]=o.root;
        void Link(int i,string title,Vector3 v){bones[i]=NodeAt(o.root,title,v);o.joints.Add(title,bones[i]);}
        Link(1,"crown",P(0,h*(crawl?.622f:.806f),neck));
        for(int j=0;j<2;j++){
            float side=j==0?-1:1;
            Link(2+j,"front"+(j==0?"L":"R"),P(side*(crawl?.24f:.204f),h*(crawl?.665f:.767f),crawl?.196f:0));
            Link(4+j,"rear"+(j==0?"L":"R"),P(side*.112f,h*(crawl?.42f:.468f),crawl?-.23f:0));
        }
        var bind=new Matrix4x4[bones.Length];
        for(int i=0;i<bind.Length;i++)bind[i]=bones[i].worldToLocalMatrix*o.root.localToWorldMatrix;
        float S(float x,float y,float v)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(x,y,v));
        foreach(var piece in s.parts){
            var mesh=piece.Item1;var verts=mesh.vertices;
            var weights=new BoneWeight[verts.Length];
            for(int i=0;i<verts.Length;i++){
                var v=verts[i];float y=v.y/h,x=Mathf.Abs(v.x);int side=v.x<0?0:1;
                float face=S(crawl?.586f:.76f,crawl?.802f:.885f,y)*(1-S(.135f,.244f,x));
                float arm=S(crawl?.188f:.159f,crawl?.304f:.26f,x)*(1-S(.674f,.828f,y))*(crawl?S(-.115f,.14f,v.z):S(.182f,.417f,y));
                float leg=(1-S(.347f,.528f,y))*(crawl?1-S(-.218f,.085f,v.z):1);
                if(face<Mathf.Max(leg,arm))face=0;
                int key=face>0?1:arm>leg?2+side:4+side;
                float w=face>0?face:Mathf.Max(arm,leg);
                weights[i]=new BoneWeight{boneIndex0=key,boneIndex1=0,weight0=w,weight1=1-w};
            }
            mesh.bindposes=bind;mesh.boneWeights=weights;
            var skin=NodeAt(o.root,mesh.name,Vector3.zero).gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.rootBone=o.root;skin.bones=bones;skin.sharedMesh=mesh;skin.sharedMaterial=piece.Item2;
            skin.localBounds=new Bounds(Vector3.up*h*.51f,P(2.34f,h+.72f,2.95f));
            skin.quality=SkinQuality.Bone2;
        }
    }
    Puppet Sew(Transform at,string id,Vector3 pos,float yaw=0,float size=1){
        var o=new Puppet{root=NodeAt(at,"Blender / "+id,pos)};
        o.root.localRotation=Quaternion.Euler(0,yaw,0);o.root.localScale=Vector3.one*size;
        foreach(var s in patterns[id]){

            var joint=NodeAt(o.root,s.joint,s.pivot);o.joints.Add(s.joint,joint);
            foreach(var piece in s.parts)Part(joint,piece.Item1,piece.Item2,Vector3.zero,Vector3.one);
        }
        return o;
    }
    static readonly string[] goods={"almond","cell","wrap","tin"};
    static readonly float[] lengths={.239f,.082f,.061175f,.113f,.080f,.15f};
    // Inventory keeps its original item IDs. Only searchable and dropped props use field meshes.
    string WorldGood(int kind){
        if(kind==1&&patterns.ContainsKey("groundCell"))return "groundCell";
        if(kind==3&&patterns.ContainsKey("groundTin"))return "groundTin";
        return goods[kind];
    }
    static readonly string[] goodsCN={"杏仁水","手电电池","止血绷带","肉罐头","白粉笔","荧光棒"};
    static readonly string[] goodsEN={"Almond water","Dry cell","Bandage","Ration","Chalk","Glow stick"};
    string ItemName(int i)=>L(goodsCN[i],goodsEN[i]);
    [Serializable] sealed class Fallen {public int kind;public Vector3 pos;}
    [Serializable] sealed class TrailSign {
        // -2: depot, -1: home hall. Outer rooms use logical address + authored leaf.
        public int room,cx,cz,surface,shape,turn,owner,id;
        public Vector3 pos,normal;
        public float seconds;
        public bool Valid(){
            return room>=-2&&room<16&&surface!=0&&id>0&&owner>=0&&owner<=1&&shape>=0&&shape<=3&&turn>=0&&turn<4
                &&normal.sqrMagnitude>.995f&&normal.sqrMagnitude<1.005f&&pos.sqrMagnitude<9000
                &&(room!=-2||InsideDock(pos))&&(shape==3?room==-2&&seconds>0&&seconds<=90&&normal.y>.96f:seconds==0&&Mathf.Abs(normal.y)<.02f);
        }
    }
    [Serializable] sealed class ShiftState{
        // Slots 0..3 are on disk in all versions. A new run starts with two tools.
        public int[] bag={0,0,0,0,1,1};
        public int chalkSpent;
        public List<TrailSign> trail=new List<TrailSign>();
        public bool CanDrop(int k)=>k>=0&&k<bag.Length&&bag[k]>(k==4&&chalkSpent!=0?1:0);
        public bool SpendTool(int k){
            if((k!=4&&k!=5)||bag[k]<1)return false;
            if(k==4&&++chalkSpent<8)return true;
            if(k==4)chalkSpent=0;
            --bag[k];return true;
        }
        public float battery=100,blood=100,calm,fatigue,recovery,hunger;
        public bool winded;
        public int openMask,takenMask;
        public List<Fallen> floor=new List<Fallen>();
        public bool spare;
        public bool scattered;public int route;
        public int stage,cycle;public float timer=61;
        public bool branch;
        public bool Sane(){
            if(!(hunger>=0&&hunger<=100&&fatigue>=0&&fatigue<=100&&recovery>=0&&recovery<=1.501f))return false;
            if(route<0||route>31||(route&4)!=0&&(route&3)!=3||(route&8)!=0&&(route&4)==0||(route&16)!=0&&(route&8)==0)return false;
            if(bag==null||(bag.Length!=4&&bag.Length!=6)||floor==null||floor.Count>24||!(battery>=0&&battery<=100&&blood>=0&&blood<=100&&calm>=0&&calm<=120&&timer>=0&&timer<=240)||stage<0||stage>3)return false;
            int total=0;
            foreach(int n in bag){if(n<0||n>8)return false;total+=n;}
            if(total>8||chalkSpent<0||chalkSpent>=8||(chalkSpent!=0&&(bag.Length<5||bag[4]==0)))return false;
            int pens0=0,pens1=0,sticks=0;
            if(trail!=null)foreach(var m in trail){
                if(m==null||!m.Valid())return false;
                if(m.shape==3)sticks++;else if(m.room==-2)pens1++;else pens0++;
            }
            if(sticks>6||pens0>32||pens1>32)return false;
            foreach(var f in floor)if(f==null||f.kind<0||f.kind>=bag.Length||!InsideDock(f.pos)||!(f.pos.sqrMagnitude<7600&&Mathf.Abs(f.pos.y)<4))return false;
            if(bag.Length==4)Array.Resize(ref bag,6);
            if(trail==null)trail=new List<TrailSign>();
            return true;
        }
    }
    ShiftState shift=new ShiftState(),reserve;
    bool bagOpen,fromPack,pickBottle,packBlock;
    float rummage,inspectYaw,inspectTilt,packTime,alertTime,bruise;
    int selected;
    string alertMsg;
    void Toast(string s,float sec=2.5f){alertMsg=s;alertTime=sec;}
    int CountPack(){int n=0;foreach(int c in shift.bag)n+=c;return n;}
    sealed class CacheBox{
        public Puppet rig;public int style;public Vector3 at,aim;public float angle;
        public int[] kinds;public Transform[] stacks;
    }
    CacheBox lootBox;int boxChoice;
    readonly List<CacheBox> crates=new List<CacheBox>();
    readonly List<Transform> loose=new List<Transform>();
    readonly Transform[] display=new Transform[6];
    Transform packView,bagArt;
    Light caseLight;
    void CacheAt(int kind,float x,float z,float yaw,params int[] items){
        string id=new[]{"tool","locker","chest"}[kind];
        float h=kind==0?.4f:kind==1?1.82f:.76f,w=kind==0?.69f:kind==1?.74f:1.08f,d=kind==0?.36f:kind==1?.48f:.62f;
        var at=P(x,0,z);
        var c=new CacheBox{rig=Sew(depot,id,at,yaw),at=at,style=kind,kinds=items,stacks=new Transform[items.Length]};
        var rot=Quaternion.Euler(0,yaw,0);
        c.aim=Yard+at+rot*P(0,kind==1?1.18f:h+.015f,-d*.5f-.037f);
        Solid(c.rig.root,P(0,h*.5f,0),P(w,h,d));
        for(int j=0;j<items.Length;j++){
            float y=kind==1?.8755f+j*.441f:kind==0?.15f:.39f;
            if(kind==1&&j==2)y=.4465f;
            var loc=P(kind==1?.056f*(1-j):(j-(items.Length-1)*.5f)*.164f,y,kind==1?-.103f:0);
            c.stacks[j]=items[j]>=4?ToolProp(c.rig.root,items[j],loc,true):Sew(c.rig.root,WorldGood(items[j]),loc,j%2==0?13:-21,1.28f).root;
        }
        Shade(x,z,w,d);crates.Add(c);
    }
    void SetupSupply(){
        CacheAt(2,1.94f,-9.1f,0,0,1,2);
        CacheAt(0,-2.05f,-9.16f,10,1,3,4);
        CacheAt(1,2.05f,-5.75f,0,2,0,3);
        CacheAt(2,-30.74f,-11,90,1,3,0);
        CacheAt(0,30.9f,-10,-90,1,2,5);
        CacheAt(1,44.83f,42.21f,0,0,3,2);
        CacheAt(0,34.2f,24,0,1,2,4);
        CacheAt(2,-15.3f,39.2f,0,3,0,5);
        FitPack();
    }
    void FitPack(){
        packView=NodeAt(eye.transform,"Pack / view",Vector3.zero);
        bagArt=Sew(packView,"satchel",P(-.186f,-.174f,.654f),-27,.80f).root;
        for(int i=0;i<display.Length;i++){
            display[i]=i<4?Sew(packView,goods[i],Vector3.zero).root:ToolProp(packView,i,Vector3.zero,false);
            display[i].gameObject.SetActive(false);
        }
        foreach(var r in packView.GetComponentsInChildren<Renderer>())r.shadowCastingMode=ShadowCastingMode.Off;
        caseLight=Lamp(packView,P(.06f,.216f,.202f),7,.73f,false,RGB(1,.88f,.69f));
        packView.gameObject.SetActive(false);
    }
    void ApplySupply(){
        for(int i=0;i<crates.Count;i++){
            var c=crates[i];c.angle=(shift.openMask&(1<<i))==0?0:1;
            DoorAngle(c);
            for(int j=0;j<c.kinds.Length;j++)c.stacks[j].gameObject.SetActive((shift.takenMask&(1<<(3*i+j)))==0);
        }
        foreach(var old in loose){old.gameObject.SetActive(false);if(Application.isPlaying)Destroy(old.gameObject);else DestroyImmediate(old.gameObject);}
        loose.Clear();
        foreach(var f in shift.floor)loose.Add(FloorItem(f.kind,f.pos));
    }
    Transform FloorItem(int kind,Vector3 pos){
        // Drop coordinates retain the old 9 mm offset in saves; new meshes have a bottom pivot.
        if(kind!=0)pos.y-=.0085f;
        if(kind>=4)return ToolProp(depot,kind,pos,true);
        return Sew(depot,WorldGood(kind),pos,kind==1?8:kind==3?-8:19,1.2f).root;
    }
    void DoorAngle(CacheBox c){
        float f=Ease01(c.angle);
        if(c.style==1)c.rig.Turn("hinge",0,106*f);else c.rig.Turn("hinge",103*f);
    }
    void HandEvent(int cue,Vector3 point){
        rummage=.56f;
        SpotNoise(cue,point,.66f);
        Announce(point,5.4f);
    }
    bool PackOne(int k,Vector3 at){
        if(CountPack()>=8){Toast(L("挎包已满，按 B 整理","Bag full  /  B"));return false;}
        shift.bag[k]++;selected=k;HandEvent(1,at);
        Toast(L("已收好  ·  ","Packed  /  ")+ItemName(k)+"     "+CountPack()+" / 8");return true;
    }
    bool LootFocus(bool tap){
        if(!inDepot||bagOpen)return false;
        for(int j=0;j<loose.Count;j++){
            var at=loose[j].position+Vector3.up*(shift.floor[j].kind==1?.011f:.062f);
            if(!Aligned(at,2.1f)||Vector3.Dot((at-eye.transform.position).normalized,eye.transform.forward)<.87f)continue;
            int k=shift.floor[j].kind;actionHint=L("E  拾取  ·  ","E  Take  /  ")+ItemName(k);
            if(tap&&PairRequest(2,j,k,shift.floor[j].pos))return true;
            if(tap&&PackOne(k,at)){
                var t=loose[j];t.gameObject.SetActive(false);if(Application.isPlaying)Destroy(t.gameObject);else DestroyImmediate(t.gameObject);
                loose.RemoveAt(j);shift.floor.RemoveAt(j);
            }
            return true;
        }
        for(int i=0;i<crates.Count;i++){
            var c=crates[i];
            var ray=c.aim-eye.transform.position;
            if(!Aligned(c.aim,2.45f)||Vector3.Dot(ray.normalized,eye.transform.forward)<.78f)continue;
            string noun=c.style==0?L("工具箱","Toolbox"):c.style==1?L("储物柜","Locker"):L("补给箱","Cache");
            if((shift.openMask&(1<<i))==0){
                actionHint=L("E  打开","E  Open ")+noun;
                if(tap&&PairRequest(0,3*i,0,c.aim-Yard))return true;
                if(tap){shift.openMask|=1<<i;HandEvent(0,c.aim);}
            }else if(c.angle<.95f)actionHint=L("翻找中…","Searching...");
            else{
                int j=0;
                if(lootBox!=c){lootBox=c;boxChoice=0;}
                int dir=Input.mouseScrollDelta.y<0?-1:1;
                if(Input.mouseScrollDelta.y!=0)boxChoice=(boxChoice+dir+c.kinds.Length)%c.kinds.Length;
                for(;j<c.kinds.Length;j++){
                    int slot=(boxChoice+j*(dir<0?c.kinds.Length-1:1))%c.kinds.Length;
                    if(c.stacks[slot].gameObject.activeSelf){boxChoice=j=slot;break;}
                }
                if(j==c.kinds.Length)actionHint=noun+L("  /  空","  /  Empty");
                else{
                    int k=c.kinds[j];
                    actionHint=L("E  拾取 ","E  Pack ")+ItemName(k)+L("    ·    滚轮换物    B 挎包","    /    Wheel cycle    B Bag");
                    if(tap&&PairRequest(1,3*i+j,k,c.aim-Yard))return true;
                    if(tap&&PackOne(k,c.aim)){shift.takenMask|=1<<(3*i+j);c.stacks[j].gameObject.SetActive(false);}
                }
            }
            return true;
        }
        return false;
    }
    static void SetPointer(bool show){
        if(!Application.isPlaying)return;
        Cursor.lockState=show?CursorLockMode.None:CursorLockMode.Locked;
        Cursor.visible=show;
    }
    void BagView(bool open){
        if(open&&!packView){NightModels(true);FitPack();}
        bagOpen=open;
        SetPointer(open||paused);
        if(packView)packView.gameObject.SetActive(open);
        if(open){
            inspectYaw=inspectTilt=packTime=0;hold=rummage=0;panelKey=true;
            kit?.ClearForeground();
            if(shift.bag[selected]==0){for(int i=0;i<shift.bag.Length;i++)if(shift.bag[i]>0){selected=i;break;}}
            LampPower();
        }
        else{packBlock=true;if(body)LampPower();}
    }
    void PresentBag(float dt){
        packTime+=dt;
        float factor=Ease01(packTime/.22f);
        packView.localPosition=P(0,-.257f*(1-factor),0);
        bagArt.localRotation=Quaternion.Euler(-5f,-27f,-4f+1.25f*Mathf.Sin(packTime*2));
        for(int i=0;i<display.Length;i++){
            bool on=selected==i&&shift.bag[i]>0;
            Transform item=display[i];item.gameObject.SetActive(on);if(!on)continue;
            float showSize=i==1?.148f:i==3?.163f:.145f;
            item.localScale=Vector3.one*(showSize/(i==2?.102f:lengths[i]));
            var rot=Quaternion.Euler(inspectTilt,inspectYaw+(i==2?19f:0f),0);
            if(i==1)rot=rot*Quaternion.Euler(-11f,0,-12f)*Quaternion.Euler(0,96f,0);
            if(i==3)rot=rot*Quaternion.Euler(-16f,0,0)*Quaternion.Euler(0,101f,0);
            item.localRotation=rot;
            item.localPosition=P(.106f,-.011f+.004f*Mathf.Sin(packTime*2),.446f)-rot*Vector3.up*(.5f*lengths[i]*item.localScale.x);
        }
    }
    bool ItemVisible(Vector3 point){
        var from=eye.transform.position;var d=point-from;
        var count=Physics.RaycastNonAlloc(from,d.normalized,sight,Mathf.Max(d.magnitude-.03f,.01f),~0,QueryTriggerInteraction.Ignore);
        if(count==sight.Length)return false;
        for(int j=0;j<count;j++)if(sight[j].collider!=body&&!sight[j].transform.IsChildOf(transform))return false;
        return true;
    }
    void DropPack(){
        if(awaitLoot)return;
        if(!inDepot){Toast(L("请在 Level 1 放下物品","Drop in Level 1"));return;}
        if(shift.bag[selected]<=0)return;
        if(!shift.CanDrop(selected)){Toast(L("用过的粉笔留在包内，只能放下整支","Only fresh chalk can be dropped"));return;}
        if(shift.floor.Count>=24){Toast(L("地面物资过多","Too many loose items"));return;}
        var p=transform.position+transform.forward*1.02f+Vector3.up*.53f;
        if(!Physics.Raycast(p,Vector3.down,out var h,1.08f,~0,QueryTriggerInteraction.Ignore)||h.normal.y<.93f||
           !InsideDock(h.point-Yard)||OnPuddle(h.point)||!ItemVisible(h.point+Vector3.up*.09f)){
            Toast(L("前方放不下，换一处干地","Find clear dry ground"));return;
        }
        var spot=h.point-Yard+Vector3.up*.009f;
        foreach(var obj in shift.floor)if((obj.pos-spot).sqrMagnitude<.0196f){Toast(L("这里已有物品","Occupied"));return;}
        if(PairRequest(3,0,selected,spot))return;
        shift.floor.Add(new Fallen{kind=selected,pos=spot});shift.bag[selected]--;
        loose.Add(FloorItem(selected,spot));
        BagView(false);HandEvent(1,h.point);
    }
    void Consume(int k){
        if(awaitLoot||toolMode>=0||wrapping>0)return;
        if(shift.bag[k]==0){Toast(L("包里没有","Out of ")+ItemName(k));return;}
        if(k>=4){
            if(k==5&&!inDepot){Toast(L("荧光棒在 Level 1 使用","Use glow sticks in Level 1"));return;}
            BagView(false);toolMode=k;hold=scuff=rummage=0;kit?.ClearForeground();LampPower();return;
        }
        if(k==0){
            if(!inDepot){Toast(L("回到 Level 1 后饮用","Drink in Level 1"));return;}
            if(!practice&&sanity.Points>=99.99){Toast(L("理智已满","Already full"));return;}
            fromPack=true;held.gameObject.SetActive(true);drinkTime=2.35f;bottle.gameObject.SetActive(true);
            bottle.SetParent(held,false);bottle.localPosition=Vector3.zero;bottle.localRotation=Quaternion.identity;
        }else if(k==1){
            if(shift.battery>96){Toast(L("电量充足","Already charged"));return;}
            shift.battery=100;wantsTorch=true;
        }else if(k==2){
            if(shift.blood>=100){Toast(L("未受伤","No wounds"));return;}
            BagView(false);wrapStart=shift.blood;wrapping=WrapSeconds;return;
        }else{
            if(shift.hunger<.5f){Toast(L("已经吃饱了","Already full"));return;}
            shift.hunger=Mathf.Max(0,shift.hunger-45f);
            CanOpen(eye.transform.position);
            if(inDepot&&LanPair.Linked){var sound=LanPair.Begin(LanPair.Tin);Vec(sound,eye.transform.position-Yard);LanPair.Commit();}
        }
        shift.bag[k]--;BagView(false);notice=4;
        if(k!=0){if(k!=3)HandEvent(k==1?2:1,eye.transform.position);Toast(L("已使用  ·  ","Used  /  ")+ItemName(k));}
    }
    static float HudScale=>Mathf.Max(.01f,Mathf.Min(Screen.height/1080f,Screen.width/1290f));
    static Rect PackCell(int i,float w,float h)=>new Rect(w*.5f-450+300*(i%3),h-210+58*(i/3),300,58);
    static int PackAt(Vector2 point,float w,float h){
        for(int i=0;i<6;i++)if(PackCell(i,w,h).Contains(point))return i;
        return -1;
    }
    static Vector2 BagPointer=>new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y)/HudScale;
    void PackAction(bool left,bool use,bool drop,Vector2 point,float w,float h){
        if(!bagOpen||paused||Dead||Drinking||motion.side)return;
        if(left){
            int clicked=PackAt(point,w,h);
            if(clicked<0)return;
            selected=clicked;
        }
        if(left||use)Consume(selected);
        else if(drop)DropPack();
    }
    void PackControls(float dt){
        pickBottle=false;
        if(Dead||motion.side||Drinking||red.Inside||toolMode>=0||wrapping>0)return;
        if(Input.GetKeyDown(KeyCode.B)&&(inDepot||bagOpen||CountPack()>0))BagView(!bagOpen);
        if(!bagOpen){
            if(!inDepot)return;
            if(Input.GetKeyDown(KeyCode.R))Consume(1);
            pickBottle=Input.GetKeyDown(KeyCode.G);
            return;
        }
        int scroll=(int)Mathf.Sign(Input.mouseScrollDelta.y);
        if(Input.mouseScrollDelta.y!=0)selected=(selected-scroll+6)%6;
        for(int i=0;i<6;i++)if(Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1+i)))selected=i;
        if(Input.GetMouseButton(1)){
            inspectYaw-=Input.GetAxisRaw("Mouse X")*5;inspectTilt=Mathf.Clamp(inspectTilt+Input.GetAxisRaw("Mouse Y")*5,-88,88);
        }
        PresentBag(dt);
        PackAction(Input.GetMouseButtonDown(0),Input.GetKeyDown(KeyCode.E),Input.GetKeyDown(KeyCode.Q),
            BagPointer,Screen.width/HudScale,Screen.height/HudScale);
    }
    float HandLift=>wrapping>0?.65f+.3f*Mathf.Sin(12*wrapping):Mathf.Sin(Mathf.PI*Mathf.Clamp01(rummage/.56f));
    void ShiftHUD(float w,float h){
        if(paused||Dead||red.Inside)return;
        FieldHUD(w,h);
        if(bruise>0)Fill(0,0,w,h,new Color(.55f,.047f,.017f,.2f*bruise));
        if(bagOpen){
            FieldInventory(w,h);
        }else if(inDepot&&(shift.battery<21||notice>0)){
            Fill(w-245,h-99,203,34,new Color(.012f,.012f,.016f,.7f));
            TextAt(w-235,h-99,190,34,L("电池 ","Cell ")+Mathf.CeilToInt(shift.battery)+"%   B "+L("挎包","Bag"),16,shift.battery<20?Amber:Color.white);
        }
        if(alertTime>0){
            Fill(w*.5f-282,h-(bagOpen?344:299),564,42,new Color(.015f,.014f,.017f,.88f));
            TextAt(w*.5f-276,h-(bagOpen?343:298),552,42,alertMsg,19,Amber,TextAnchor.MiddleCenter);
        }
    }

    // Grid sampled from the actual colliders. Flood-fill toward a stimulus at hearing/
    // vision cadence; never translate through a wall just because the destination is free.
    const int NX=175,NZ=130;
    const float Grid=.635f;
    byte[] walkMap;
    readonly int[] fifo=new int[NX*NZ],routeFrom=new int[NX*NZ];
    static readonly int[] offsets={-1,1,NX,-NX};
    Vector3 Tile(int i){
        var p=P((i%NX-87)*Grid,0,(i/NX-46)*Grid+14);p.y=BasinBed(p);return p;
    }
    int TileId(Vector3 p)=>Mathf.Clamp(Mathf.RoundToInt(p.x/Grid)+87,1,NX-2)+NX*Mathf.Clamp(Mathf.RoundToInt((p.z-14)/Grid)+46,1,NZ-2);
    bool ClearPath(Vector3 a,Vector3 b){
        Vector3 d=b-a;
        if(d.sqrMagnitude<.0001f)return true;
        var p=Yard+a;
        return !Physics.CapsuleCast(p+Vector3.up*.43f,p+Vector3.up*1.62f,.335f,d.normalized,d.magnitude,~0,QueryTriggerInteraction.Ignore);
    }
    int Closest(Vector3 point){
        if(walkMap==null){Survey();if(walkMap==null)return -1;}
        int best=-1,mid=TileId(point);float d=10000;
        for(int r=0;r<=5;r++){
            for(int y=-r;y<=r;y++)for(int x=-r;x<=r;x++){
                int i=mid+y*NX+x;
                if(i<=0||i>=walkMap.Length||walkMap[i]==0)continue;
                var p=Tile(i);float ds=(p-point).sqrMagnitude;
                if(ds<d&&!Physics.Linecast(point+Yard+Vector3.up*.69f,p+Yard+Vector3.up*.69f,~0,QueryTriggerInteraction.Ignore)){best=i;d=ds;}
            }
            if(best>=0)break;
        }
        return best;
    }
    bool Route(Vector3 a,Vector3 b,out Vector3 next){
        next=a;
        if(!InsideDock(a)||!InsideDock(b))return false;
        if((a-b).sqrMagnitude<25&&ClearPath(a,b)){next=b;return true;}
        int start=Closest(a),end=Closest(b);
        if(start<0||end<0)return false;
        if(!FlowTo(start,end))return false;
        int id=start;next=Tile(id);
        for(int i=0;i<7&&id!=end;i++){
            id=routeFrom[id];var step=Tile(id);
            if(!ClearPath(a,step))break;
            next=step;
        }
        return true;
    }
    enum Drive{Patrol,Investigate,Chase,Search,Withdraw,Stalk,Ambush}
    // Each instance keeps its own index window. Arrange triangles only once, from
    // hood to boots. Advancing the window reveals one mesh while peeling the other.
    sealed class PeelBand {
        const int Bands=72;
        readonly SkinnedMeshRenderer body;
        readonly Mesh surface;
        readonly int[] ends=new int[Bands+1];
        readonly bool coat;
        int previous=-1;
        public PeelBand(SkinnedMeshRenderer owner,Mesh mesh,bool suit,float height){
            body=owner;surface=mesh;coat=suit;
            var points=mesh.vertices;var order=mesh.triangles;
            int[] group=new int[order.Length/3];
            for(int i=0;i<group.Length;i++){
                int j=i*3;
                Vector3 center=(points[order[j]]+points[order[j+1]]+points[order[j+2]])/3;
                float y=center.y/height+.038f*Mathf.Sin(center.x*18+center.z*6)+.021f*Mathf.Cos(center.z*35);
                // Roll a sleeve off with its shoulder. A vertical-only cutoff would
                // leave a second pair of gloves hanging beside the creature's hands.
                if(Mathf.Abs(center.x)>.206f&&center.y>.57f){
                    float edge=Mathf.InverseLerp(.206f,.245f,Mathf.Abs(center.x));
                    float arm=(suit?.765f:.703f)+.037f*Mathf.Clamp01(center.y/height)+.011f*Mathf.Sin(26*center.z);
                    y=Mathf.Lerp(y,arm,edge);
                }
                int band=Mathf.Clamp((int)((1-y)*Bands),0,Bands-1);
                group[i]=band;ends[band+1]+=3;
            }
            for(int i=1;i<ends.Length;i++)ends[i]+=ends[i-1];
            var offset=(int[])ends.Clone();
            int[] sorted=new int[order.Length];
            for(int i=0;i<group.Length;i++){
                int slot=offset[group[i]];
                for(int j=0;j<3;j++)sorted[slot+j]=order[i*3+j];
                offset[group[i]]+=3;
            }
            mesh.triangles=sorted;body.sharedMesh=mesh;
        }
        public void Set(float progress){
            int slice=Mathf.Clamp(Mathf.RoundToInt(progress*Bands),0,Bands);
            if(slice==previous)return;
            previous=slice;
            int begin=coat?ends[slice]:0;
            int length=coat?ends[Bands]-begin:ends[slice];
            body.enabled=length!=0;
            if(length==0)return;
            var desc=new SubMeshDescriptor(begin,length,MeshTopology.Triangles){
                bounds=surface.bounds,firstVertex=0,vertexCount=surface.vertexCount
            };
            surface.SetSubMesh(0,desc,MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontValidateIndices);
        }
    }
    sealed class DoubleSkin{
        public Transform[] bone;
        public PeelBand suit;
        public PeelBand[] interior;
        public float change,step,breath;
    }
    void DressDouble(Stalker actor){
        if(kit==null||!available[2])return;
        var root=actor.rig.root;
        var inner=root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        if(inner.Length==0)return;
        var d=actor.doubleSkin=new DoubleSkin{interior=new PeelBand[inner.Length]};
        for(int i=0;i<inner.Length;i++){
            // Two slot roots can share one GLB and animation clips but not a peel mask.
            var unique=Keep(UnityEngine.Object.Instantiate(inner[i].sharedMesh));
            d.interior[i]=new PeelBand(inner[i],unique,false,1.88f);
        }
        var suit=kit.BorrowSuit(root,out d.bone);
        d.suit=new PeelBand(suit,suit.sharedMesh,true,Mathf.Max(1,suit.sharedMesh.bounds.max.y));
        UpdateDisguise(actor,0,0);
    }
    void UpdateDisguise(Stalker a,float dt,float speed){
        var d=a.doubleSkin;
        if(d==null)return;
        bool hunt=a.mode==Drive.Chase;
        d.change=Mathf.MoveTowards(d.change,hunt?1:0,dt/(hunt?.72f:1.1f));
        float t=Ease01(d.change);
        d.suit?.Set(Mathf.InverseLerp(.13f,1,t));
        foreach(var band in d.interior)band.Set(Mathf.InverseLerp(0,.85f,t));
        // The disguise is player height; only the unveiled creature reaches 1.5x.
        a.rig.root.localScale=Vector3.one*(1+.5f*Ease01(Mathf.InverseLerp(.28f,1,t)));
        if(t>=1)return;
        d.breath=Mathf.Repeat(d.breath+dt*2,6.2831853f);
        d.step=Mathf.Repeat(d.step+speed*dt*5.4f,6.2831853f);
        float pace=Mathf.Clamp01(speed)*(1-t);
        float swing=Mathf.Sin(d.step)*pace, strain=Mathf.Sin(Mathf.PI*t);
        var bones=d.bone;
        bones[0].localPosition=P(.014f*swing,.86f-.019f*Mathf.Abs(swing)-.036f*strain,0);
        bones[1].localRotation=Quaternion.Euler(2+Mathf.Sin(d.breath)*1.6f+strain*17,5*swing,-strain*9);
        bones[2].localRotation=Quaternion.Euler(3-23*strain,-4*swing,21*strain);
        for(int i=0;i<2;i++){
            int k=3+3*i;
            float side=i==0?-1:1,arc=side*swing*18;
            float bend=Mathf.Max(0,Mathf.Cos(d.step)*side)*pace*20;
            bones[k].localRotation=Quaternion.Euler(-arc-bend*.42f,0,0);
            bones[k+1].localRotation=Quaternion.Euler(bend,0,0);
            bones[k+2].localRotation=Quaternion.Euler(arc-bend*.58f,0,0);
            bones[k+6].localRotation=Quaternion.Euler(arc*.86f-22*strain,0,side*3*strain);
            bones[k+7].localRotation=Quaternion.Euler(-13-26*strain,0,0);
        }
    }
    sealed class Stalker{
        public bool chasingPeer;
        public readonly MotionLine wire=new MotionLine();
        public Vector3 routeGoal;
        public float travelRate,blockedTime,animationDebt,detour;
        public Renderer[] display;
        public DoubleSkin doubleSkin;
        public readonly List<DetailBand> ranges=new List<DetailBand>();
        public bool distant;
        public int kind;public Puppet rig;public Drive mode;
        public Vector3 here,last,next,goal;public float think,forget,contact,wait,phase,beat,step;
        public AudioSource throat;public AudioLowPassFilter muffler;
        public float strike,sway,posture,retry,visibleTime,trail;
        public Vector3 aim,trailPoint;
        public Renderer[] face;public Color[] light,tint;
        public float fadeLeft,luminance;
        public MaterialPropertyBlock emission;
    }
    readonly Stalker[] beasts=new Stalker[10];
    static readonly Vector3[] walks={P(-33,0,-7),P(-33,0,21),P(-33,0,31),P(1,0,31),P(33,0,31),P(33,0,-8),P(0,0,-3),P(-33,0,55),P(39,0,54)};
    readonly System.Random weatherDice=new System.Random(10357);
    void SetupBeasts(){
        var groundShade=Keep(new Material(dockWater){name="Contact / shadow",renderQueue=2988});
        groundShade.SetFloat("_Mode",3);
        for(int i=0;i<3;i++){
            var voice=Channel("Footprints / "+i,24);
            var a=beasts[i]=new Stalker{kind=i,rig=new Puppet{root=NodeAt(depot,species[i],Vector3.zero)},throat=voice,muffler=voice.gameObject.AddComponent<AudioLowPassFilter>()};
            OpenActorSlot(i,System.IO.Path.Combine(SlotRoot(),species[i]));
            a.rig.root.localScale=Vector3.one*1.5f;
            if(available[i])CacheJoints(a);
            if(i!=0)FilmPlane(a.rig.root,groundShade,P(0,.021f,0),i==1?P(1.14f,2.31f,1):P(.93f,.79f,1),"Shade").localRotation=Quaternion.Euler(90,0,0);
            a.rig.root.gameObject.SetActive(false);
        }
        // The first three slots also serve the existing F8 single-creature tests.
        for(int slot=3;slot<beasts.Length;slot++)MakeDouble(slot,slot==3?1:slot==4?2:0);
        foreach(var actor in beasts)if(actor.kind==1&&available[1])PrepareRanges(actor);
        // Do not clone a first-person shell into a second creature slot.
        foreach(var actor in beasts)if(actor.kind==2)DressDouble(actor);
    }
    void MakeDouble(int slot,int kind){
        var original=beasts[kind].rig;
        Transform root=UnityEngine.Object.Instantiate(original.root,depot,false);
        root.name=species[kind]+" / "+slot;
        var voice=Channel("Footprints / "+slot,24);
        var a=beasts[slot]=new Stalker{kind=kind,rig=new Puppet{root=root},throat=voice,muffler=voice.gameObject.AddComponent<AudioLowPassFilter>()};
        if(!available[kind])return;
        // Map via sibling indices. Several imported bones can have the same name.
        Transform CopyOf(Transform old){
            if(old==original.root)return root;
            return CopyOf(old.parent).GetChild(old.GetSiblingIndex());
        }
        foreach(var pair in original.joints)a.rig.joints[pair.Key]=CopyOf(pair.Value);
        var src=original.motion;
        if(src!=null)a.rig.motion=new Skeleton{bones=Array.ConvertAll(src.bones,CopyOf),clips=src.clips,stride=.37f};
        CacheJoints(a);
    }
    int darkLimit;
    float nextLightSample,spawnDelay,biteGuard;
    // Estimate local shaft light from enabled ceiling fixtures, not the player's beam.
    float LocalLight(Vector3 floor){
        var p=Yard+floor+Vector3.up*1.22f;
        float illumination=0;
        for(int i=0;i<circuits.Count;i++){
            var ray=circuitPos[i]-p;
            float d2=ray.sqrMagnitude,r2=radiusSq[i];
            if(d2>=r2||d2<.001f)continue;
            var bulb=circuits[i];if(!bulb||!bulb.isActiveAndEnabled||bulb.intensity<=0)continue;
            float w=1-d2/r2;
            float gain=bulb.intensity*w*w/Mathf.Max(1,d2);
            if(gain<.25f)continue;
            if(Physics.Raycast(p,ray.normalized,Mathf.Sqrt(d2)-.08f,~0,QueryTriggerInteraction.Ignore))continue;
            illumination+=gain;
            if(illumination>=4)return illumination;
        }
        return illumination;
    }
    int DarkQuota(){
        if(Sheltered||shift.stage==3)return 0;
        float light=LocalLight(transform.position-Yard);
        if(light>=4)return 0;
        if(shift.stage==2&&!shift.branch)return light<.4f?6:4;
        if(shift.stage==1||serviceOff||shift.stage==2)return light<1?3:2;
        return light<.8f?2:1;
    }
    void Dissolve(Stalker a){
        if(a.kind!=0||!a.rig.root.gameObject.activeSelf||a.fadeLeft>0)return;
        a.fadeLeft=1.08f;a.strike=0;a.throat.Stop();a.next=a.here;
    }
    void SleepActors(){
        foreach(var a in beasts)if(a!=null){a.throat.Stop();a.rig.root.gameObject.SetActive(false);a.retry=a.fadeLeft=0;}
        nextLightSample=spawnDelay=biteGuard=0;darkLimit=0;
    }
    void ArriveActor(int slot,Vector3 p){
        var a=beasts[slot];int k=a.kind;
        if(!available[k])return;
        a.wire.Clear();a.travelRate=a.animationDebt=a.blockedTime=a.detour=0;a.routeGoal=Vector3.one*999;
        a.fadeLeft=0;
        a.chasingPeer=false;a.here=a.next=a.last=p;a.rig.root.localPosition=p;
        a.rig.root.localRotation=Quaternion.LookRotation(Flat(transform.position-Yard-p));
        a.think=slot<3?0:.013f*slot;a.beat=a.phase=0;a.step=.28f;a.wait=.7f;a.forget=0;a.contact=1.75f;
        a.strike=a.sway=a.posture=a.trail=a.visibleTime=0;
        a.throat.pitch=1;
        if(k==0)SmileLight(a,practice?1:.015f);
        a.goal=walks[(k*2+shift.cycle+(slot>=3?slot:0))%walks.Length];a.mode=Drive.Patrol;
        if(a.doubleSkin!=null){
            a.doubleSkin.change=a.doubleSkin.step=a.doubleSkin.breath=0;
            UpdateDisguise(a,0,0);
        }
        a.rig.root.gameObject.SetActive(true);
    }
    static Vector3 Flat(Vector3 p){p.y=0;return p.sqrMagnitude<.00001f?Vector3.forward:p.normalized;}
    void WakeAt(int slot,Vector3 target,bool near){
        int kind=beasts[slot].kind;
        if(!available[kind])return;
        Survey();
        for(int j=0;j<32;j++){
            var radial=Quaternion.Euler(0,(j*137+slot*103)%360,0)*Vector3.forward;
            var raw=target+radial*((near?6.5f:11f)+j%6);
            int id=Closest(raw);if(id<0)continue;
            var floor=Tile(id);
            if((floor-target).sqrMagnitude<32)continue;
            if(!near&&(!CanArrive(kind,floor)||kind==0&&LocalLight(floor)>=4))continue;
            bool crowded=false;
            foreach(var other in beasts)if(other.rig.root.gameObject.activeSelf&&(floor-other.here).sqrMagnitude<20){crowded=true;break;}
            if(crowded||!Route(floor,target,out _))continue;
            ArriveActor(slot,floor);return;
        }
    }
    bool Sight(Vector3 from,Vector3 target){
        var origin=Yard+from+Vector3.up*1.24f;
        var dir=Yard+target+Vector3.up*1.26f-origin;
        int hits=Physics.RaycastNonAlloc(origin,dir.normalized,sight,dir.magnitude,~0,QueryTriggerInteraction.Ignore);
        for(int j=0;j<hits;j++)if(sight[j].collider!=body)return false;
        return hits<sight.Length;
    }
    void Announce(Vector3 at,float radius){
        if(!inDepot||Sheltered)return;
        foreach(var a in beasts){
            if(a==null||!a.rig.root.gameObject.activeSelf||a.mode==Drive.Chase&&a.kind!=1||a.mode==Drive.Withdraw||a.kind==0)continue;
            if(a.mode==Drive.Stalk)continue;
            var p=at-Yard;
            float limit=(a.kind==1?1.5f:.73f)*radius;
            if((p-a.here).sqrMagnitude>limit*limit)continue;
            float hearing=limit*(Sight(a.here,p)?1:.47f);
            if((p-a.here).sqrMagnitude>hearing*hearing)continue;
            if(a.kind==1){a.trail=7;a.trailPoint=p;if(a.mode==Drive.Chase)continue;}
            p.y=BasinBed(p);a.last=p;a.mode=Drive.Investigate;a.forget=4.7f;a.think=0;
        }
    }
    // If the nearest graph node is behind a corner, try reachable side steps.
    // Never move through walls, interrupt a wait / ambush or unfreeze a smile.
    void RecoverPath(Stalker a,float dt,float speed){
        a.detour=Mathf.Max(0,a.detour-dt);
        if(speed>.09f||a.wait>0||a.strike>0||a.mode==Drive.Stalk||
           (a.routeGoal-a.here).sqrMagnitude<1.5f||a.routeGoal.x>100){a.blockedTime=0;return;}
        a.blockedTime+=dt;
        if(a.blockedTime<.46f||walkMap==null)return;
        a.blockedTime=0;
        float best=float.MaxValue;Vector3 choice=a.here;
        int mid=TileId(a.here);
        for(int z=-2;z<=2;z++)for(int x=-2;x<=2;x++){
            int i=mid+x+NX*z;
            if(i<=0||i>=walkMap.Length||walkMap[i]==0)continue;
            Vector3 pt=Tile(i);
            float score=(pt-a.routeGoal).sqrMagnitude;
            if(score>=best||(pt-a.here).sqrMagnitude<.3f||!ClearPath(a.here,pt))continue;
            best=score;choice=pt;
        }
        if(best<float.MaxValue){a.next=choice;a.detour=.43f;}
        else if(a.mode==Drive.Ambush||a.mode==Drive.Search)a.forget=0;
        else if(a.mode==Drive.Patrol)a.goal=walks[weatherDice.Next(walks.Length)];
        a.think=0;
    }
    void Decide(Stalker a,float seconds){
        if(!available[a.kind])return;
        Vector3 you=transform.position-Yard;you.y=BasinBed(you);
        bool away=PeerTarget(a,you);
        if(away){you=peerGoal;you.y=BasinBed(you);}
        bool sheltered=Sheltered&&!away;
        Vector3 delta=you-a.here;float dist=delta.magnitude;
        int k=a.kind;
        bool line=!sheltered&&dist<23&&Sight(a.here,you);
        float sightRadius=k==0?20:k==1?((away?peerTorch:wantsTorch)?12:7):a.mode==Drive.Chase?15f:6.2f;
        bool spotted=line&&dist<sightRadius&&
            (k!=1||dist<3||Vector3.Dot(a.rig.root.forward,Flat(delta))>.19f);
        bool beam=line&&BeamHolds(a,delta);
        a.forget-=seconds;
        a.trail-=seconds;
        if(sheltered&&a.mode!=Drive.Patrol&&a.mode!=Drive.Withdraw){a.mode=Drive.Patrol;a.goal=walks[3];}
        if(k==1&&!spotted&&!sheltered&&a.trail>0&&(a.mode==Drive.Search||a.mode==Drive.Ambush)&&(a.trailPoint-a.here).sqrMagnitude>1.5f){
            a.mode=Drive.Investigate;a.last=a.trailPoint;a.forget=2.8f;a.trail=0;
        }
        if(a.mode==Drive.Withdraw&&a.forget<=0)a.mode=Drive.Patrol;
        if(!away&&Tail(a,you,delta,dist,line))return;
        if(a.mode!=Drive.Withdraw){
            if(spotted&&!beam){
                a.chasingPeer=away;
                if(a.mode!=Drive.Chase){
                    a.beat=1;
                    if(k==2){
                        a.throat.Stop();a.wait=Mathf.Max(a.wait,.48f);
                        a.rig.root.localRotation=Quaternion.LookRotation(Flat(delta));
                    }
                    Growl(a);
                }
                a.mode=Drive.Chase;a.last=you;a.forget=2.7f;
            }else if(a.mode==Drive.Chase||a.mode==Drive.Investigate){
                if(a.forget<=0||((k!=2||a.mode!=Drive.Chase)&&(a.here-a.last).sqrMagnitude<.29f)){
                    if(k==1&&a.mode==Drive.Chase){
                        a.mode=Drive.Ambush;a.forget=7.2f;a.goal=Funnel(a);
                    }else{
                    a.mode=Drive.Search;a.forget=4.2f;
                    int id=Closest(a.last+Quaternion.Euler(0,weatherDice.Next(360),0)*Vector3.forward*2.8f);
                    if(id>=0)a.goal=Tile(id);
                    }
                }
            }else if(a.mode==Drive.Ambush){
                if(a.forget<=0){a.mode=Drive.Search;a.forget=2.3f;}
                else if((a.goal-a.here).sqrMagnitude<.56f){
                    a.next=a.here;a.rig.root.localRotation=Quaternion.LookRotation(Flat(a.last-a.here));return;
                }
            }else if(a.mode==Drive.Search&&a.forget<=0)a.mode=Drive.Patrol;
        }
        if(a.mode==Drive.Patrol&&(a.here-a.goal).sqrMagnitude<1.4f)a.goal=walks[weatherDice.Next(walks.Length)];
        Vector3 dest=a.mode==Drive.Chase||a.mode==Drive.Investigate?a.last:a.goal;
        dest.y=BasinBed(dest);
        if(pairRun&&a.kind!=0&&!beam){
            // Keep a validated waypoint until it is near or the target turns.
            if(a.detour>0)return;
            if((a.routeGoal-dest).sqrMagnitude<.4f&&(a.next-a.here).sqrMagnitude>1.35f&&
                a.blockedTime<.16f&&ClearPath(a.here,a.next))return;
            a.routeGoal=dest;
        }
        if(!Route(a.here,dest,out a.next)){a.next=a.here;a.goal=walks[weatherDice.Next(walks.Length)];}
        if(beam)a.next=a.here;
    }
    bool BeamHolds(Stalker a,Vector3 toPlayer){
        if(InPeerBeam(a))return true;
        if(a.kind!=0||!wantsTorch||!torch.enabled||toPlayer.sqrMagnitude>torch.range*torch.range)return false;
        var toFace=Yard+a.here+Vector3.up*1.57f-eye.transform.position;
        return Vector3.Dot(eye.transform.forward,toFace.normalized)>.946f&&Sight(a.here,transform.position-Yard);
    }
    // Contact is resolved every frame, not on the slower pathfinding timer.
    void ResolveContact(Stalker a){
        if(a.fadeLeft>0||a.contact>0||impact>0||Dead||Sheltered||(a.kind==1&&biteGuard>0))return;
        if(a.kind!=0&&a.mode!=Drive.Chase)return;
        if(a.doubleSkin!=null&&a.doubleSkin.change<1f)return;
        var you=transform.position-Yard;you.y=BasinBed(you);
        var delta=you-a.here;
        if(a.kind!=0&&a.mode==Drive.Chase&&delta.sqrMagnitude<(a.kind==1?7.84f:6.76f)&&Sight(a.here,you))Strike(a,delta);
        if(delta.sqrMagnitude>=1.22f*1.22f||BeamHolds(a,delta)||!Sight(a.here,you))return;
        EndTools();if(bagOpen)BagView(false);
        if(Drinking){
            if(fromPack)shift.bag[0]++; // Interrupted before Sip applied the benefit.
            ResetBottle();
        }
        if(a.kind==0||a.kind==2){
            shift.blood=0;sanity.SetPoints(0);
            assailant=a;StepExposure(0);
            return;
        }
        // A bite cannot finish the player, even at low HP or SAN.
        Strike(a,delta);
        shift.blood=Mathf.Max(1,shift.blood-29);biteGuard=1.25f;
        a.mode=Drive.Withdraw;a.wait=1.25f;a.contact=5.8f;a.forget=3.2f;
        a.goal=walks[weatherDice.Next(walks.Length)];a.next=a.here;
        bruise=1;notice=4;Growl(a);
        Toast(L("被猎犬咬伤了  ·  按住 Shift 跑开，安全后按 B 包扎","Bitten  /  Hold Shift to run, then B for bandages"));
    }
    float AnimationStep(Stalker a,float dt,float square){
        if(!pairRun||square<100||a.strike>0){float d=dt+a.animationDebt;a.animationDebt=0;return d;}
        if(a.display==null)a.display=a.rig.root.GetComponentsInChildren<Renderer>(true);
        a.animationDebt+=dt;
        bool visible=false;
        foreach(var r in a.display)if(r&&r.isVisible){visible=true;break;}
        if(!visible&&a.animationDebt<.0833f)return 0;
        float step=a.animationDebt;a.animationDebt=0;return step;
    }
    void StridePose(Stalker a,float dt,float speed,Vector3 rel){
        var head=a.rig.root;int k=a.kind;
        if(a.rig.motion!=null)a.rig.motion.Tick(dt,speed);
        else if(k!=0){
        a.phase+=dt*(1.3f+speed*(k==1?4.32f:3.55f));
        float walk=Mathf.Sin(a.phase)*Mathf.Clamp01(speed);
        head.localPosition=a.here+Vector3.up*(.026f*Mathf.Abs(walk));
        a.rig.Turn("frontL",walk*(k==1?18:21),0,k==2?4:0);a.rig.Turn("frontR",-walk*(k==1?18:21),0,k==2?-4:0);
        a.rig.Turn("rearL",-walk*26);a.rig.Turn("rearR",walk*26);
        a.rig.Turn("crown",k==2?9:0,Mathf.Cos(a.phase*.84f)*8,(k==2&&rel.sqrMagnitude<41?38:6)*Mathf.Sin(a.phase*.39f));
        if(k==1)a.rig.Turn("crown",3+7*Mathf.Sin(a.phase*.54f),9*Mathf.Cos(a.phase*.83f),4*walk);
        }
        if(k!=0)ThreatPose(a,dt,rel.magnitude);
    }
    void MoveActor(Stalker a,float dt){
        if(!available[a.kind]||!a.rig.root.gameObject.activeSelf)return;
        Vector3 previous=a.here;
        int k=a.kind;
        if(a.fadeLeft<=0){a.think-=dt;a.contact-=dt;a.step-=dt;a.wait-=dt;a.beat-=dt;}
        var head=a.rig.root;
        if(a.fadeLeft<=0&&a.think<=0){
            Decide(a,.18f);
            a.think=pairRun?Mathf.Max(.025f,a.think+.18f):.18f;
            if(Dead)return;
        }
        var d=a.next-a.here;var rel=transform.position-Yard-a.here;
        if(k==0){
            if(a.fadeLeft>0){
                a.fadeLeft=Mathf.Max(0,a.fadeLeft-dt);
                Vector3 look=Flat(rel);
                head.localRotation=Quaternion.LookRotation(look);
                SmileLight(a,Mathf.Min(a.luminance,Ease01(a.fadeLeft/1.08f)));
                if(a.fadeLeft<=0){head.gameObject.SetActive(false);a.retry=2.5f;}
                return;
            }
            a.visibleTime+=dt;
            SmileLight(a,practice?1:.015f+.985f*Ease01(a.visibleTime/1.46f));
        }
        if(k==1&&a.ranges.Count>0)RangeTick(a,rel.sqrMagnitude);
        if(k==2)Lure(a,rel.magnitude);
        float speed=a.mode==Drive.Chase?(k==0?2.45f:k==1?3.95f:3.90f):
            a.mode==Drive.Stalk?2.04f:a.mode==Drive.Ambush?2.25f:a.mode==Drive.Investigate?(k==1?1.69f:2.46f):1.13f;
        if(k==0&&Vector3.Dot(eye.transform.forward,-Flat(rel))>.91f)speed*=.16f;
        if(k==0&&BeamHolds(a,rel))speed=0;
        if(a.wait>0||d.sqrMagnitude<.0025f)speed=0;
        var dest=Vector3.MoveTowards(a.here,a.next,speed*dt);
        if(speed>0){
            Vector3 push=Vector3.zero;
            foreach(var other in beasts){
                if(a==other||!other.rig.root.gameObject.activeSelf||other.fadeLeft>0)continue;
                Vector3 gap=a.here-other.here;gap.y=0;
                if(gap.sqrMagnitude<1.21f)push+=Flat(gap)*(1.1f-gap.magnitude);
            }
            dest=Vector3.MoveTowards(a.here,dest+push*(dt*2.2f),speed*dt);
            dest.y=BasinBed(dest);
            if(!Refuge(dest)&&ClearPath(a.here,dest))a.here=dest;else speed=0;
        }
        if(pairRun&&k!=0&&dt>0){
            speed=Mathf.Min(4.2f,Vector3.Distance(a.here,previous)/dt);
            RecoverPath(a,dt,speed);
        }
        if(k==2)UpdateDisguise(a,dt,speed);
        ResolveContact(a);
        if(Dead)return;
        if(a.wait>0)speed=0;
        if(k==0){
            // Keep the static smile facing the player, even when the beam stops it.
            var toPlayer=transform.position-Yard-a.here;
            toPlayer.y=0;
            if(toPlayer.sqrMagnitude>.00001f)head.localRotation=Quaternion.LookRotation(toPlayer);
        }else if(d.sqrMagnitude>.0025f){
            head.localRotation=Quaternion.RotateTowards(head.localRotation,Quaternion.LookRotation(Flat(d)),dt*282);
        }
        head.localPosition=a.here;
        float poseStep=AnimationStep(a,dt,rel.sqrMagnitude);
        if(poseStep>0)StridePose(a,poseStep,speed,rel);
        a.throat.transform.position=head.position+Vector3.up*(k==1?.7f:1.54f);
        if(a.beat<=0){if(k!=2||a.mode==Drive.Chase)Growl(a);a.beat=3.1f+(float)weatherDice.NextDouble()*2.8f;}
        if(k!=0&&a.mode!=Drive.Stalk&&a.step<=0&&speed>.3f){
            bool wet=Flooded(a.here);
            if(!muted)a.throat.PlayOneShot(soles[(wet?6:0)+weatherDice.Next(6)],gait*.49f);
            if(wet)WaterStep(head.position);
            a.step=k==2&&speed<1.3f?.54f:Mathf.Clamp(1.02f/speed,.22f,.73f);
        }
    }
    void Growl(Stalker a){
        if(!muted)a.throat.PlayOneShot(foley[5+a.kind],.8f*voiceLevel);
    }

    // Circuit phases: live -> brownout -> outage -> sequential relight.
    readonly List<Transform> rotors=new List<Transform>();
    readonly List<Light> circuits=new List<Light>();
    readonly List<Renderer> tubes=new List<Renderer>();
    readonly List<Light> emergency=new List<Light>();
    readonly List<Transform> droplets=new List<Transform>();
    float rotorPhase,rotorSpeed=1,spray,scanAcoustics,metalAt,recall,silentStep;
    Vector3 sprayAt,echoAt;
    int recallSteps,previousBank=-99;
    bool rehearsing;
    readonly List<AudioLowPassFilter> walls=new List<AudioLowPassFilter>();
    readonly List<AudioSource> sounds=new List<AudioSource>();
    AudioClip[] foley;AudioSource echoTail;
    readonly List<Light> spill=new List<Light>();
    void FitDetails(){
        // Rotate only the axle assembly, in the plane of each wall.
        foreach(var site in fanSites){
            var housing=Detail(depot,"FanCase",site.at,site.yaw,site.size);
            rotors.Add(Detail(housing,"Impeller",Vector3.zero));
        }
        for(int j=0;j<5;j++)Sew(depot,"loom",P(35.786f,.51f,17.35f+1.85f*j),90,.56f);
        for(int i=0;i<15;i++){
            var mat=Keep(new Material(dockWater){name="Bleed / "+i,renderQueue=2968});
            mat.SetFloat("_Mode",2);mat.SetFloat("_Seed",.51f+17.7f*i);
            bool rear=i>=5;
            float x=rear?(i<10?-52+(i-5)*8.4f:12+(i-10)*9.6f):-8.6f+i*4.1f;
            if(rear&&(Mathf.Abs(x+33)<3||Mathf.Abs(x-20)<3||Mathf.Abs(x-52.5f)<3))continue;
            var point=P(x,3.12f,rear?42.982f:-14.983f);
            FilmPlane(depot,mat,point,P(2.05f+i%3,3.06f,1),"Capillary leak").localRotation=Quaternion.Euler(0,rear?0:180,0);
        }
        foreach(var l in depot.GetComponentsInChildren<Light>(true))circuits.Add(l);
        CacheFixtures();
        foreach(var r in depot.GetComponentsInChildren<MeshRenderer>(true))
            if(r.gameObject.activeSelf&&(r.sharedMaterial==tube||r.sharedMaterial==amberLamp))tubes.Add(r);
        foreach(var point in new[]{P(-4,2.51f,14.82f),P(4,2.54f,-14.84f),P(-29.27f,2.79f,14.84f),P(29.12f,2.79f,14.84f),P(-35.2f,2.42f,42.84f),P(33,2.46f,42.8f),P(3.12f,2.13f,35.77f),P(32.68f,2.48f,14.81f)}){
            bool reverse=point.z<0;
            Sew(depot,"exit",point,reverse?180:0);
            emergency.Add(Lamp(depot,point+P(0,-.16f,reverse?.2f:-.2f),21,16.5f,false,RGB(1,.209f,.09f)));
        }
        // Diffuse skylight left after the fixtures trip. Static pools, not player fill.
        foreach(float x in new[]{-33f,0f,33f})foreach(float z in new[]{-6f,9f,23f,37f}){
            var sky=Lamp(depot,P(x+.65f,3.12f,z),100,14.5f,false,RGB(.38f,.55f,.79f));
            sky.enabled=false;spill.Add(sky);
        }
        foreach(float x in new[]{-45f,-24f,0f,20f,45f}){
            var sky=Lamp(depot,P(x,3.24f,54.7f),109,19,false,RGB(.39f,.52f,.76f));sky.enabled=false;spill.Add(sky);
        }
        for(int j=0;j<14;j++){
            var d=Sew(depot,"splash",Vector3.zero).root;
            d.GetComponentInChildren<MeshRenderer>().sharedMaterial=inks["steel"];d.gameObject.SetActive(false);droplets.Add(d);
        }
    }
    void SprayTick(float dt){
        if(spray<=0)return;
        spray=Mathf.Max(0,spray-dt);
        float t=1-spray/.41f;
        for(int j=0;j<droplets.Count;j++){
            var d=droplets[j];
            if(t>=1){d.gameObject.SetActive(false);continue;}
            var dir=Quaternion.Euler(0,j*137.5f,0);
            d.gameObject.SetActive(true);
            d.position=sprayAt+dir*P(0,(.37f+.09f*(j%5))*t*(1-t),.064f+t*(.12f+.069f*(j%4)));
            d.rotation=dir*Quaternion.Euler(21+102*t,0,0);
            d.localScale=Vector3.one*(.38f+.18f*(j%3))*(1-t*.7f);
        }
    }
    void Distribute(int banks,bool force=false){
        int key=banks+(shift.branch?10:0)+(serviceOff?20:0);
        if(previousBank==key&&!force)return;
        previousBank=key;
        foreach(var l in circuits){
            if(!l)continue;
            int bank=TripBank(l.transform.position.x);
            bool service=maintenance.Contains(l);
            l.enabled=service?(shift.branch||(!serviceOff&&bank<banks)):bank<banks;
        }
        foreach(var r in tubes){
            if(!r)continue; // Batch() retires the original renderers at the end of the frame.
            bool service=serviceRoom&&r.transform.IsChildOf(serviceRoom);
            int bank=TripBank(r.bounds.center.x);
            r.enabled=service?(shift.branch||(!serviceOff&&bank<banks)):bank<banks;
        }
        foreach(var l in spill)l.enabled=banks<6&&TripBank(l.transform.position.x)>=banks;
        foreach(var l in emergency)l.intensity=banks==6?4:327;
    }
    void DimGrid(bool demo){
        rehearsing=demo;shift.stage=2;shift.timer=demo?19:30+weatherDice.Next(9);
        shift.branch=false;blackout=shift.timer;Distribute(0,true);
        SpotNoise(3,eye.transform.position,.62f);
        Toast(L("主电源中断   /   05 区可恢复支路","Blackout / service panel in 05"),3.5f);
        nextLightSample=0;spawnDelay=1.46f;
        if(!Dead&&!Sheltered&&!beasts[0].rig.root.gameObject.activeSelf)WakeAt(0,transform.position-Yard,false);
    }
    void RestoreGrid(){
        int before=shift.stage;if(before!=0)shift.cycle++;
        shift.stage=0;shift.timer=75+weatherDice.Next(42);shift.branch=false;
        blackout=0;rehearsing=false;Distribute(6,true);
        foreach(var actor in beasts)Dissolve(actor);
        nextLightSample=0;spawnDelay=2.6f;
        if(before>0)Toast(L("主电源已恢复","Mains restored"));
    }
    void PowerTick(float dt){
        shift.timer-=dt;
        if(shift.stage==0&&shift.timer<=0){
            reverseTrip=transform.position.x>0;shift.stage=1;shift.timer=5.2f;SpotNoise(3,eye.transform.position,.43f);
        }
        if(shift.stage==1){
            RollingTrip();
            if(shift.timer<=0)DimGrid(false);
        }else if(shift.stage==2){
            blackout=Mathf.Max(.01f,shift.timer);
            if(shift.timer<=0){
                if(rehearsing)RestoreGrid();
                else{shift.stage=3;shift.timer=4.2f;SpotNoise(2,eye.transform.position,.58f);}
            }
        }else if(shift.stage==3){
            int n=Mathf.Clamp(1+(int)((4.2f-shift.timer)/.7f),1,6);
            if(previousBank%10!=n)SpotNoise(2,Yard+P(-46+18*(n-1),2.3f,transform.position.z-Yard.z),.62f);
            Distribute(n);if(shift.timer<=0)RestoreGrid();
        }
        rotorSpeed=Mathf.MoveTowards(rotorSpeed,shift.stage==0?1:shift.stage==3?.64f:0,dt*.34f);
        rotorPhase=Mathf.Repeat(rotorPhase+dt*rotorSpeed*246,360);
        foreach(var rotor in rotors)rotor.localRotation=Quaternion.Euler(0,0,rotorPhase);
    }
    void NightAudio(){
        foley=new AudioClip[9];
        // Original Foley: latch, cloth, relay, fuse wind-down, coupling rattle,
        // air through teeth, a two-voice growl, intake of breath, falling drops.
        for(int id=0;id<foley.Length;id++){
            const int hz=24000;int n=(int)(hz*new[]{.59f,.44f,.31f,1.52f,1.78f,1.51f,1.4f,1.64f,.63f}[id]);
            var data=new float[n];float lo=0,hi=0,rumble=0;
            var dice=new System.Random(1403+id);
            for(int j=0;j<n;j++){
                float t=j/(float)hz,u=j/(float)n,noise=(float)dice.NextDouble()*2-1;
                lo+=(noise-lo)*.085f;hi+=(noise-hi)*.51f;rumble+=(noise-rumble)*.018f;
                float h=hi-lo,ph=t*6.2831853f,env=Mathf.Sin(u*Mathf.PI);
                float sharp=Mathf.Exp(-t*44)+.7f*Mathf.Exp(-Mathf.Abs(t-.123f)*66);
                float sample;
                switch(id){
                    case 0:sample=(lo+h*.49f+Mathf.Sin(ph*366)*.26f)*sharp+env*.16f*(lo+Mathf.Sin(ph*(355-139*u)));break;
                    case 1:sample=(lo+h*.37f)*env*(.5f+.43f*Mathf.Cos(ph*8));break;
                    case 2:sample=(hi+Mathf.Sin(ph*655)*.21f)*sharp;break;
                    case 3:sample=sharp*lo+env*(.15f*Mathf.Sin(ph*(128-60*u))+.54f*rumble+lo*.23f);break;
                    case 4:sample=(Mathf.Sin(ph*239)+.36f*Mathf.Sin(ph*701)+lo)*.27f*(Mathf.Exp(-4*t)+.61f*Mathf.Exp(-12*Mathf.Abs(t-.32f)));break;
                    case 5:sample=env*(.34f*h+.18f*lo+.059f*Mathf.Sin(ph*(867+72*u)));break;
                    case 6:sample=env*(1.12f*rumble+.44f*lo+.13f*Mathf.Sin(86*ph+Mathf.Sin(ph*21)*2)+.096f*Mathf.Sin(ph*123));break;
                    case 7:sample=(lo*.65f+.41f*rumble+h*.156f)*env*(.6f+.4f*Mathf.Sin(ph*1.3f));break;
                    default:sample=Mathf.Exp(-9*t)*(.11f*Mathf.Sin(ph*(1108-485*u))+.35f*lo+.27f*h);break;
                }
                data[j]=Mathf.Clamp(sample,-.88f,.88f)*Mathf.Min(1,Mathf.Min(j/84f,(n-j)/128f));
            }
            var clip=Keep(AudioClip.Create("Shift cue "+id,n,1,hz,false));clip.SetData(data,0);foley[id]=clip;
        }
        foreach(var src in plantSounds)walls.Add(src.gameObject.AddComponent<AudioLowPassFilter>());
        for(int j=0;j<6;j++){
            var src=Channel("Corridor / "+j,25);src.gameObject.AddComponent<AudioLowPassFilter>();sounds.Add(src);
        }
        echoTail=Channel("Rear response",12);
    }
    int soundNext;
    void SpotNoise(int k,Vector3 at,float vol){
        if(muted||!inDepot||sounds.Count==0)return;
        var s=sounds[soundNext++%sounds.Count];
        s.Stop();s.transform.position=at;s.pitch=.947f+.036f*weatherDice.Next(4);
        s.GetComponent<AudioLowPassFilter>().cutoffFrequency=Obscured(at)?940:16900;
        s.PlayOneShot(foley[k],vol*(k<3?gait:hum));
    }
    bool Obscured(Vector3 at)=>Physics.Linecast(eye.transform.position,at,~0,QueryTriggerInteraction.Ignore);
    void Rebound(AudioClip clip,bool running){
        if(!inDepot||muted)return;
        var p=transform.position;
        echoTail.transform.position=p-transform.forward*1.8f+Vector3.up*.52f;
        echoTail.pitch=.968f;
        echoTail.clip=clip;echoTail.volume=gait*(p.x< -11&&p.z<335?.109f:.044f);
        echoTail.PlayDelayed(p.x< -11?.119f:.069f);
    }
    void SpatialTick(float dt){
        scanAcoustics-=dt;metalAt-=dt;
        if(scanAcoustics<=0){
            scanAcoustics=.147f;
            for(int j=0;j<walls.Count;j++)walls[j].cutoffFrequency=Obscured(plantSounds[j].transform.position)?810:15800;
            foreach(var a in beasts)if(a.rig.root.gameObject.activeSelf)a.muffler.cutoffFrequency=Obscured(a.throat.transform.position)?840:14800;
        }
        if(metalAt<=0){
            metalAt=3.4f+weatherDice.Next(5);
            bool pool=transform.position.x< -11&&transform.position.z>335;
            var pt=pool?P(-34+weatherDice.Next(6),0,27+weatherDice.Next(5)):P(30.64f,2.6f,18+weatherDice.Next(14));
            SpotNoise(pool?8:4,Yard+pt,.73f);
            if(pool)WaterStep(Yard+pt);
        }
        if(travelSpeed>.62f){silentStep+=dt;recallSteps=0;}
        else if(silentStep>3.7f){
            if(weatherDice.Next(4)==0){recallSteps=2;recall=.41f;echoAt=transform.position-transform.forward*3.75f;}
            silentStep=0;
        }
        if(recallSteps>0&&(recall-=dt)<=0){
            if(!muted){
                var src=sounds[soundNext++%sounds.Count];src.transform.position=echoAt;
                src.GetComponent<AudioLowPassFilter>().cutoffFrequency=Obscured(echoAt)?951:4300;
                src.PlayOneShot(soles[weatherDice.Next(6)],gait*.42f);
            }
            recall=.446f;recallSteps--;
        }
    }
    void BuildNight(){
        NightModels();SetupSupply();BuildNorth();FitDetails();SetupBeasts();NightAudio();
    }
    float entryTime;
    void ResetShiftView(){
        EndTools();trailDirty=true;
        if(!depot||packView==null)return;
        if(bagOpen)BagView(false);
        packBlock=false;alertTime=entryTime=rummage=bruise=recall=silentStep=spray=0;
        recallSteps=0;metalAt=5;
        foreach(var d in droplets)d.gameObject.SetActive(false);
        foreach(var s in sounds)s.Stop();echoTail.Stop();SleepActors();
        blackout=shift.stage>=2?Mathf.Max(.05f,shift.timer):0;
        ResetArc();
        reverseTrip=transform.position.x>0;
        Distribute(blackout>0?0:6,true);ApplySupply();Survey();
        ClearSteps();senseTime=answerRest=breathLoad=clothSnap=0;alternateCall=false;
    }
    void NightTick(float dt){
        if(Dead)return;
        entryTime+=dt;
        if(!PairFollower)AgeSigns(dt);
        bruise=Mathf.Max(0,bruise-dt*1.9f);rummage=Mathf.Max(0,rummage-dt);alertTime=Mathf.Max(0,alertTime-dt);
        shift.calm=Mathf.Max(0,shift.calm-dt);
        bool beam=wantsTorch&&!Drinking&&!bagOpen;
        bool boostView=recording&&!bagOpen&&!Drinking&&!HandsBusy&&Input.GetKey(KeyCode.LeftAlt)&&shift.battery>0;
        if(boostView&&!viewFill)viewFill=Lamp(eye.transform,P(0,0,.14f),3.2f,4.2f,false,RGB(.72f,.93f,.87f));
        if(viewFill)viewFill.enabled=boostView;
        if(beam||boostView){
            shift.battery=Mathf.Max(0,shift.battery-dt*((beam?.275f:0)+(boostView?.55f:0)));
            if(shift.battery<=0){if(viewFill)viewFill.enabled=false;wantsTorch=false;LampPower();Toast(L("电池耗尽   /   R 换电池","Battery empty / R"));}
        }
        for(int i=0;i<crates.Count;i++){
            CacheBox c=crates[i];
            if((shift.openMask&(1<<i))!=0&&c.angle<1){c.angle=Mathf.MoveTowards(c.angle,1,dt*2);DoorAngle(c);}
        }
        if(!PairFollower)PowerTick(dt);else biteGuard=Mathf.Max(0,biteGuard-dt);
        SprayTick(dt);SpatialTick(dt);
        ArcTick(dt);if(!PairFollower)ScheduleCast(dt);StockVisibility();AnswerSteps(dt);CheckAtlas(dt);
        float actorDt=pairRun&&dt>0?Mathf.Clamp(Time.deltaTime,dt,.12f):dt;
        foreach(var a in beasts){if(PairFollower)PairActor(a,actorDt);else MoveActor(a,actorDt);if(Dead)break;}
        if(Pursued())Adrenaline();
    }
    void DrillActor(int k){
        if(!practice||!inDepot||k<0||k>2)return;
        if(!available[k]){
            Toast(species[k]+"  ·  "+slotNotice[k]+"   /   实体模型 > "+species[k],4);return;
        }
        if(k==0)DimGrid(true);
        Survey();SleepActors();
        var target=transform.position-Yard+transform.forward*(k==0?6.4f:7.6f);
        int id=Closest(target);
        if(id>=0)ArriveActor(k,Tile(id));else WakeAt(k,transform.position-Yard,true);
        Toast(new[]{"笑魇   /   接触即死，用手电照住它","猎犬   /   咬伤后按住 Shift 跑开","窃皮者   /   当心穿防护服的人"}[k]);
    }
}



// North loop. Coordinates are relative to Yard. Mesh keys originate in 北线资产.blend.
public sealed partial class HdrpWalk {
    readonly Dictionary<string,List<(Mesh mesh,Material mat)>> northArt=new Dictionary<string,List<(Mesh,Material)>>();
    readonly AudioClip[] messages=new AudioClip[3];
    AudioSource recorder;
    Transform gate08,sideDoor,lowDoor,runner;
    Light gateLamp;
    readonly List<Light> rowLights=new List<Light>();
    readonly List<Renderer> rowGlass=new List<Renderer>();
    readonly List<Vector3> routeClues=new List<Vector3>();
    static readonly Vector3 latch08=P(20,1.32f,42.79f);
    const float Rise=1.36f;

    readonly List<(Vector3 at,float yaw,float size)> fanSites=new List<(Vector3,float,float)>();
    readonly List<(int at,string line)>[] radioCues={null,new List<(int,string)>(),new List<(int,string)>()};
    void ReadReceiver(System.IO.BinaryReader r){
        if(r.ReadInt32()!=0x31305852)throw new Exception("Receiver signature");
        var finishes=new Dictionary<string,Material>();
        int m=r.ReadInt32();
        for(int j=0;j<m;j++){
            string id=r.ReadString();var mat=Stock(r,id);
            mat.enableInstancing=true;
            finishes.Add(id,mat);
        }
        if(r.ReadInt32()!=8)throw new Exception("Receiver models");
        for(int i=0;i<8;i++){
            string name=r.ReadString();
            int n=r.ReadInt32();
            var group=new List<(Mesh,Material)>();northArt.Add(name,group);
            for(int j=0;j<n;j++){
                var mat=finishes[r.ReadString()];
                group.Add((StockMesh(r,"Receiver / "+name),mat));
            }
        }
        for(int i=1;i<=2;i++){
            int n=r.ReadInt32(),previous=-1;
            if(n<1||n>20)throw new Exception("VHF cues");
            for(int j=0;j<n;j++){
                int at=r.ReadInt32();
                if(at<=previous||at>=messages[i].samples)throw new Exception("VHF cue offset");
                radioCues[i].Add((at,r.ReadString()));previous=at;
            }
        }
    }
    void ReadNorth(System.IO.BinaryReader r){
        if(r.ReadInt32()!=0x31435241)throw new Exception("Annex signature");
        int count=r.ReadInt32();
        if(count!=15)throw new Exception("Annex kit");
        for(int i=0;i<count;i++){
            string key=r.ReadString();int n=r.ReadInt32();
            var parts=new List<(Mesh,Material)>();northArt.Add(key,parts);
            for(int j=0;j<n;j++){
                string finish=r.ReadString();var mesh=StockMesh(r,"North / "+key+" / "+finish);
                parts.Add((mesh,inks[finish]));
            }
        }
        for(int k=0;k<messages.Length;k++){
            int n=r.ReadInt32();if(n<2205||n>660000)throw new Exception("Transmission length");
            if(k==0){
                // Skip the legacy Chinese PCM without allocating a clip.
                r.BaseStream.Seek(2L*n,System.IO.SeekOrigin.Current);
                messages[0]=Resources.Load<AudioClip>("CallEN");
                secondCall=Resources.Load<AudioClip>("TraceEN");
                if(!messages[0])throw new Exception("Missing English lure");
                continue;
            }
            var a=new float[n];for(int i=0;i<n;i++)a[i]=r.ReadInt16()/32768f;
            var clip=Keep(AudioClip.Create("VHF "+k,n,1,22050,false));clip.SetData(a,0);messages[k]=clip;
        }
    }
    Transform Detail(Transform root,string name,Vector3 at,float yaw=0,float scale=1){
        var t=NodeAt(root,name,at);t.localRotation=Quaternion.Euler(0,yaw,0);t.localScale=Vector3.one*scale;
        foreach(var part in northArt[name])Part(t,part.mesh,part.mat,Vector3.zero,Vector3.one);
        return t;
    }
    void NorthOpenings(Transform t,Material skin,bool wet){
        void Wall(float a,float b){
            float x=(a+b)*.5f;
            Slab(t,skin,x,2.35f,43.1f,b-a,4.7f,.2f,true);
            Slab(t,patina,x,.82f,42.97f,b-a,1.64f,.039f);
            Slab(t,honey,x,1.64f,42.96f,b-a,.085f,.047f);
        }
        if(wet){Wall(-55,-35);Wall(-31,-11);}
        else{Wall(11,18);Wall(22,50.5f);Wall(54.5f,55);}
        foreach(float x in wet?new[]{-33f}:new[]{20f,52.5f}){
            Slab(t,graphite,x,3.95f,43.1f,4,1.5f,.21f,true);
            foreach(int s in new[]{-1,1})Slab(t,gunmetal,x+s*2,1.61f,43,.108f,3.22f,.36f);
        }
    }
    static float Platform(float x)=>Rise*Mathf.Clamp01((12-Mathf.Abs(x))/6f);
    void BuildNorth(){
        var t=NodeAt(depot,"09-12 / North yard",Vector3.zero);
        var skin=Stone(weathered,5,1.35f);var floor=Stone(concrete,7,6);
        // No hidden floor at the crest. Single box collider per grade with matching endpoints.
        Slab(t,floor,-33.5f,-.12f,54.5f,43,.24f,23,true);
        Slab(t,floor,33.5f,-.12f,54.5f,43,.24f,23,true);
        Slab(t,Stone(concrete,3,6),0,Rise-.12f,54.5f,12,.24f,23,true);
        foreach(int s in new[]{-1,1}){
            var ramp=NodeAt(t,"Grade / 1:4.41",P(9*s,Rise*.5f,54.5f));
            ramp.localRotation=Quaternion.Euler(0,0,-s*Mathf.Atan2(Rise,6)*Mathf.Rad2Deg);
            float run=Mathf.Sqrt(36+Rise*Rise);
            Slab(ramp,Stone(concrete,2,6),0,-.12f,0,run,.24f,23,true);
            foreach(float z in new[]{-3f,3f})Slab(ramp,honey,0,.004f,z,run,.007f,.107f);
            Slab(t,skin,55*s,2.7f,54.5f,.24f,5.4f,23,true);
        }
        for(int i=0;i<5;i++){
            float x=-44+i*22;
            Slab(t,skin,x,5.53f,54.5f,22,.26f,23,true);
            Slab(t,skin,x,2.7f,66.09f,22,5.4f,.18f,true);
            Slab(t,patina,x,1f,65.97f,22,2,.046f);
            Slab(t,honey,x,2f,65.96f,22,.087f,.056f);
        }
        Slab(t,skin,0,2.7f,42.91f,22,5.4f,.19f,true);
        Slab(t,concrete,0,5.05f,43.1f,110,.7f,.2f,true);
        foreach(float x in new[]{-48f,-36,-24,-12,0,12,24,36,48}){
            Slab(t,graphite,x,5.17f,54.5f,.34f,.46f,23);
            foreach(float z in new[]{47.65f,61.55f}){
                if(x==0&&z<50)continue;
                Overhead(t,x,4.42f,z,x==0||x==36||x== -48,594,10.7f);
            }
            if(x==0)continue;
            var rail=NodeAt(depot,"Independent circuit",Vector3.zero);
            Overhead(rail,x,4.45f,54.6f,false,702,10.4f);
            rowLights.Add(dockLighting[dockLighting.Count-1]);
            foreach(var r in rail.GetComponentsInChildren<Renderer>())if(r.sharedMaterial==tube)rowGlass.Add(r);
        }
        foreach(float x in new[]{-44f,-29,-18,29,44})foreach(float z in new[]{49.6f,60.4f}){
            Slab(t,concrete,x,2.7f,z,.87f,5.4f,.87f,true);
            Slab(t,patina,x,1.05f,z,.9f,1.92f,.9f);
            Slab(t,honey,x,2.08f,z,.917f,.138f,.917f);
            Slab(t,graphite,x,.18f,z,.95f,.36f,.95f);
            Slab(t,graphite,x,5.08f,z,1.37f,.67f,1.37f);
            foreach(int side in new[]{-1,1})Detail(t,x<0?"sign0":"sign1",P(x,1.62f,z+side*.46f),side<0?0:180,.245f);
        }
        foreach(float z in new[]{50.8f,58.2f}){
            Slab(t,graphite,0,4.98f,z,110,.36f,.37f);
            Slab(t,gunmetal,0,4.52f,z,110,.46f,.74f);
            for(int j=-13;j<14;j++)Slab(t,inks["ash"],j*4,4.52f,z,.069f,.5f,.78f);
        }
        // Long-stay bays, damaged barriers and a service aisle.
        for(int j=0;j<11;j++){
            float x=-52+j*3.45f;
            Slab(t,ivory,x,.005f,62.54f,.078f,.008f,6.7f);
            Slab(t,ivory,x,.005f,46.34f,.078f,.008f,6.44f);
        }
        void Car(int index,float x,float z,float yaw){
            string name="Car"+index;
            var car=Detail(t,name,P(x,0,z),yaw);
            var bounds=northArt[name][0].mesh.bounds;
            foreach(var part in northArt[name])bounds.Encapsulate(part.mesh.bounds);
            Solid(car,bounds.center,Vector3.Scale(bounds.size,P(.96f,.98f,.98f)));
            Shade(x,z,bounds.size.x,bounds.size.z);
        }
        Car(0,-50.2f,62,8);Car(1,-39.83f,62.3f,-4);Car(2,-22.65f,62,7);
        Car(3,-46.7f,46.44f,181);Car(4,-26.1f,46.44f,172);
        foreach(float x in new[]{-50.2f,-39.83f,-22.65f}){
            Lamp(depot,P(x+.42f,2.79f,58.26f),235,6.8f,false,RGB(.67f,.79f,1));
            Place(t,"litter",x-1.02f,58.18f,x*3.7f);
        }
        Place(t,"wheels",-42.14f,62.33f,15);Place(t,"litter",-41.32f,58,-11);Place(t,"sign",-50.1f,56,10);
        Wood(t,-20.12f,46,2);Place(t,"cart",-18,47,60);Drum(t,-18,61.8f);
        foreach(float x in new[]{-18f,-15.75f,-13.5f})Wood(t,x,63,2);
        // Separate the raised dispatch platform from the road, with two exits.
        foreach(int s in new[]{-1,1}){
            foreach(float z in new[]{48.2f,61.6f}){
                Slab(t,graphite,s*5.76f,Rise+.62f,z,.09f,.09f,6.4f);
                Slab(t,honey,s*5.76f,Rise+1.05f,z,.098f,.09f,6.4f);
                for(int j=-1;j<=1;j++)Slab(t,gunmetal,s*5.76f,Rise+.52f,z+j*3.16f,.108f,1.04f,.108f);
                Solid(t,P(s*5.76f,Rise+.55f,z),P(.11f,1.1f,6.38f));
            }
        }
        var landing=NodeAt(t,"Manifest counter",P(0,Rise,0));
        Detail(landing,"desk",P(2,0,64.7f));Solid(landing,P(2,.4f,64.7f),P(2.09f,.8f,.9f));
        Place(landing,"stool",3.17f,63.92f,14);Place(landing,"rack",-3.84f,62.3f,90,1.65f);
        Place(landing,"box",2.67f,64.61f,0,.83f,.81f,false);
        Place(landing,"case",3.8f,46,7,1.16f);
        Overhead(t,0,4.48f,55,true,727,10);
        Place(landing,"litter",.77f,64.28f,31);
        Place(landing,"cart",-2.19f,63.84f,19);
        Place(landing,"red",-.79f,65.49f,-20);
        Place(landing,"ladder",4.52f,65.62f,0,1.22f);
        // 08 is a sealed destination, not a bypass from the new road.
        foreach(float x in new[]{16f,24f})Slab(t,skin,x,2.7f,47,.3f,5.4f,8,true);
        Slab(t,skin,20,2.7f,51,8.3f,5.4f,.29f,true);
        Overhead(t,20,3.85f,47,true,553,6);Detail(t,"sign9",P(20,2.42f,50.77f));
        Place(t,"door",20,50.56f,0,1.07f,0,false);
        // North stores remain a through route; room 11 has only the west vent.
        void Divider(float lo,float hi)=>Slab(t,skin,31,2.7f,(lo+hi)*.5f,.27f,5.4f,hi-lo,true);
        Divider(43,46);Divider(50,53);Divider(57,66);
        Slab(t,gunmetal,31,4.94f,48,.32f,.92f,4,true);
        Slab(t,skin,31,4.53f,55,.32f,1.74f,4,true);
        // Recess the opening through the wall, with 1.34 m of clear headroom.
        foreach(float z in new[]{58.025f,63.975f})
            Slab(t,skin,39,2.7f,z,1.9f,5.4f,4.05f,true);
        Slab(t,skin,39,3.39f,61,1.9f,4.02f,1.9f,true);
        var lining=Stone(gunmetal,2,1);
        Slab(t,lining,39,1.36f,61,1.92f,.04f,1.9f,true);
        Slab(t,lining,39,.003f,61,1.92f,.006f,1.9f);
        foreach(int side in new[]{-1,1}){
            Slab(t,lining,39,.67f,61+side*.926f,1.92f,1.34f,.048f,true);
            foreach(float x in new[]{38.04f,38.72f,39.34f,39.96f})
                Slab(t,graphite,x,.67f,61+side*.89f,.046f,1.34f,.034f);
            Slab(t,honey,39+side*.965f,1.362f,61,.027f,.05f,1.92f);
            Detail(t,"sign3",P(39+side*1.01f,1.83f,61),-90*side,.73f);
        }
        Lamp(depot,P(38.99f,1.16f,61),32,2.59f,false,RGB(1,.49f,.21f));
        Slab(t,skin,41.76f,2.7f,56,5.6f,5.4f,.2f,true);
        Slab(t,skin,51.8f,2.7f,56,6.4f,5.4f,.2f,true);
        Slab(t,skin,46.59f,4.34f,56,4.1f,2.12f,.24f,true);
        Slab(t,skin,47,3.68f,61,16,.23f,10,true);
        Overhead(t,46.6f,3.2f,60.6f,true,368,8);Overhead(t,51.83f,3.2f,63.5f,false,254,6);
        foreach(float x in new[]{44.2f,51f}){
            Detail(t,"desk",P(x,0,61.54f));Solid(t,P(x,.396f,61.54f),P(2.12f,.8f,.89f));
            foreach(int s in new[]{-1,1})Place(t,"stool",x+s*.7f,60.65f,27*s);
            Place(t,"can",x+.68f,61.39f,14,1.25f,.803f,false);
        }
        Place(t,"case",53.9f,64,0);
        Place(t,"rack",40.3f,64.7f,0,1.6f);Place(t,"bin",53.36f,57.2f,-12);
        Place(t,"litter",51,62.17f,-28);Place(t,"bed",43.28f,64.8f,90);
        foreach(float x in new[]{36.4f,41.6f,47.65f}){
            Prop(t,stockRack,rackMat,P(x,1.26f,47.07f),P(1.44f,2.52f,5.6f));
            Wood(t,x+1.53f,45.73f,2);Wood(t,x+1.7f,47.32f,3);
        }
        Place(t,"cart",37.8f,51.35f,90,1.22f);
        Place(t,"engine",24.85f,63.3f,18);Wood(t,21.34f,61.9f,2);
        // Labels are modelled lettering. Do not use floating objective arrows.
        void Label(int n,float x,float y,float z,float yaw=0)=>Detail(t,"sign"+n,P(x,y,z),yaw);
        Label(0,-33,3.69f,42.83f);Label(0,-33,2.87f,65.84f);
        Label(1,0,4.11f,65.83f);Label(2,46.59f,2.99f,55.82f);
        Label(4,20,3.74f,42.79f);Label(5,52.5f,3.72f,43.32f,180);
        Label(6,52.5f,3.72f,42.79f);Label(6,31.23f,3.88f,55,-90);
        Label(7,33,2.38f,26.94f,180);Label(8,46.49f,2.38f,42.83f);
        Label(6,-.02f,3.35f,43.13f,180);
        void Clue(string key,float x,float y,float z,float yaw=0){
            var pos=P(x,y,z);var q=Quaternion.Euler(0,yaw,0);
            bool desk=key=="VHF";
            Detail(t,key,pos,yaw,desk?1:1.34f);
            routeClues.Add(Yard+pos+q*(desk?P(0,.17f,-.19f):Vector3.back*.16f));
            Lamp(depot,pos+q*P(0,.62f,-.83f),26,2.25f,false,RGB(1,.67f,.31f));
        }
        Clue("memo",49.74f,1.46f,36.23f,90);
        Clue("VHF",1.69f,Rise+.801f,64.64f,6);
        Clue("VHF",50.73f,.801f,61.52f,-11);
        Clue("memo",-33,1.42f,65.83f);
        foreach(var pos in new[]{P(0,3.34f,64.34f),P(-33,2.67f,64.37f),P(46.55f,2.34f,64.6f),P(36.32f,2.47f,61)})Lamp(depot,pos,95,4.3f,false,RGB(1,.78f,.58f));
        Batch(t);
        Transform Track(float x,float y,float z,float yaw){
            var leaf=Detail(depot,"shutter",P(x,y,z),yaw);
            Solid(leaf,P(0,1.61f,0),P(3.98f,3.22f,.145f));
            return leaf;
        }
        gate08=Track(20,0,43,0);
        lowDoor=Track(31,1.33f,48,90);
        Track(46.6f,0,56,0);
        sideDoor=Track(31,3.24f,55,90);
        gateLamp=Lamp(depot,P(20,2.84f,42.1f),89,4.36f,false,RGB(1,.1f,.03f));
        recorder=Channel("Last transmission",13);
    }
}


// Story flags belong to ShiftState, so F8 keeps an isolated copy.
public sealed partial class HdrpWalk {
    const int CampNote=1,LogTape=2,Feed=4,Unlatched=8,GateCleared=16;
    bool Has(int mask)=>(shift.route&mask)==mask;
    static bool Refuge(Vector3 p)=>p.x>43.2f&&p.x<49.8f&&p.z>35.3f&&p.z<43||
        p.x>16.2f&&p.x<23.8f&&p.z>43.35f&&p.z<50.8f;
    bool Sheltered=>inDepot&&Refuge(transform.position-Yard);
    readonly System.Random arcDice=new System.Random();
    float lift08,subtitleTime,dramaTimer,beatClock,doorLift,helpClock;
    int eventId=-1,lastEvent=-1,knock,footCount;
    string subtitle;
    bool inCamp;
    void Scatter(){
        if(!inDepot||shift.scattered)return;
        shift.scattered=true;
        var sites=new[]{P(-34,0,48),P(-43,0,58),P(-18,0,55.6f),P(-2.6f,Rise,48),P(1.7f,Rise,63),
            P(43.8f,0,59),P(50.7f,0,52),P(35.94f,0,57.6f),P(24.6f,0,56),P(-31,0,61),P(15,0,61)};
        for(int i=0;i<sites.Length&&shift.floor.Count<24;i++){
            int j=arcDice.Next(i,sites.Length);var pick=sites[j];sites[j]=sites[i];
            if(shift.floor.Exists(g=>(g.pos-pick).sqrMagnitude<.25f))continue;
            shift.floor.Add(new Fallen{kind=new[]{1,3,2,1,3,2,1,3}[i%8],pos=pick+Vector3.up*.009f});
            if(i>=7)break;
        }
    }
    void ResetArc(){
        ResetFall();
        if(!gate08)return;
        Scatter();subtitleTime=0;radioId=0;subtitle="";inCamp=false;eventId=lastEvent=-1;helpClock=8;
        dramaTimer=arcDice.Next(12,24);footCount=0;knock=0;
        recorder.Stop();if(runner)runner.gameObject.SetActive(false);
        lift08=Has(Unlatched)?3.16f:0;doorLift=3.24f;
        walkMap=null;GatePose();
    }
    void GatePose(){
        bool change08=(gate08.localPosition.y>=2.01f)!=(lift08>=2.01f);
        bool changeSide=(sideDoor.localPosition.y>=2.01f)!=(doorLift>=2.01f);
        gate08.localPosition=P(20,lift08,43);
        sideDoor.localPosition=P(31,doorLift,55);
        if(change08)DoorGrid(20,43);
        if(changeSide)DoorGrid(31,55);
        gateLamp.color=Has(Feed)?RGB(.07f,.97f,.46f):RGB(1,.12f,.035f);
    }
    string NextTask(){
        if(!Has(CampNote))return L("07 临时营地  /  查找右墙上的交班条","07  /  Read the camp memo");
        if(!Has(LogTape))return L("10 装卸台  /  收听桌上的电台","10  /  Listen to the radio on the desk");
        if(!Has(Feed))return L("05 维修廊  /  接通应急柜","05  /  Reset a service breaker");
        if(!Has(Unlatched))return L("08 转运闸门  /  启动卷帘门","08  /  Raise the shutter");
        return Has(GateCleared)&&pairRun?L("本段完成  /  可继续探索","Clear  /  Free exploration"):Has(GateCleared)?L("本段完成  /  可继续探索，01 可返回","Clear  /  Return at 01"):L("08  /  进入闸后交接区","08  /  Enter the transfer bay");
    }
    int radioId;
    string RadioCaption(int index,int sample){
        var rows=radioCues[index];
        for(int i=rows.Count-1;i>=0;i--)if(sample>=rows[i].at)return rows[i].line;
        return "";
    }
    void Radio(int index,Vector3 point){
        recorder.Stop();recorder.transform.position=point;recorder.clip=messages[index];
        recorder.volume=voiceLevel*.94f;recorder.mute=muted;
        radioId=index;subtitleTime=messages[index].length;subtitle="";
        if(Application.isPlaying)recorder.Play();
    }
    void AdvanceCaption(float dt){
        subtitleTime=Mathf.Max(0,subtitleTime-dt);
        if(radioId==0)return;
        var clip=messages[radioId];
        int sample=recorder.isPlaying?recorder.timeSamples:Mathf.RoundToInt((clip.length-subtitleTime)*clip.frequency);
        if(recorder.isPlaying)subtitleTime=(clip.samples-sample)/(float)clip.frequency;
        subtitle=RadioCaption(radioId,sample);
        if(subtitleTime<=0){radioId=0;subtitle="";}
    }
    bool ClueFocus(bool press){
        if(!inDepot)return false;
        if(Aligned(Yard+P(46.6f,1.45f,55.86f),3.15f)){
            hold=0;usingSeam=true;
            actionHint=L("门已卡死，左侧 12 号风道可蹲行  [Ctrl]","Jammed. Crouch through duct 12 on the left  [Ctrl]");
            return true;
        }
        for(int i=0;i<routeClues.Count;i++){
            var pos=routeClues[i];
            if(!Aligned(pos,2.38f)||Vector3.Dot(eye.transform.forward,(pos-eye.transform.position).normalized)<.87f)continue;
            hold=0;usingSeam=true;
            actionHint=i==0?L("E  阅读交班条","E  Camp note"):
                i==3?L("E  查看寻人便条","E  Read memo"):L("E  收听电台","E  Listen to radio");
            if(!press)return true;
            if(i==0||i==3){radioId=0;recorder.Stop();}
            if(i==0){
                shift.route|=CampNote;
                subtitle=L("“最后一班去了 10 装卸台。电台留在高台尽头的桌上。”","Last shift went to 10. The radio is on the desk at the end of the platform.");
                subtitleTime=7;
            }else if(i==1){
                shift.route|=LogTape;
                Radio(1,pos);
            }else if(i==2)Radio(2,pos);
            else {subtitle=L("“沿泵站往东走就是 07 营地。别跟着穿工作服的人。”","Camp 07 is east of the pumps. Do not follow the worker.");subtitleTime=6;}
            notice=8;return true;
        }
        if(!Has(Unlatched)&&Aligned(Yard+latch08,2.7f)){
            hold=0;usingSeam=true;
            actionHint=Has(Feed)?L("E  升起 08 转运闸门","E  Raise gate 08"):NextTask();
            if(press&&Has(Feed)){
                if(PairRequest(5,0,0,latch08))return true;
                shift.route|=Unlatched;SpotNoise(4,Yard+latch08,.94f);notice=5;
            }
            return true;
        }
        return false;
    }
    void ObjectiveHUD(float w,float h){
        if(!inDepot||Dead||paused)return;
        if(subtitleTime>0&&!string.IsNullOrEmpty(subtitle)){
            float width=Mathf.Min(760,w-60);
            float y=h-78;
            if(bagOpen)y=h-353;else if(w<1660)y=h-283;
            Fill((w-width)*.5f,y,width,44,new Color(.018f,.023f,.026f,.87f));
            TextAt((w-width)*.5f,y,width,44,subtitle,21,Color.white,TextAnchor.MiddleCenter);
        }
        if(bagOpen)return;
        if(pinSan||notice>0||Sheltered){
            Fill(46,h-214,410,39,new Color(.008f,.014f,.015f,.8f));
            TextAt(59,h-214,390,38,NextTask(),17,Amber);
        }
    }
    void ArcTick(float dt){
        var p=transform.position-Yard;
        AdvanceCaption(dt);helpClock-=dt;
        if(!PairFollower&&Has(Unlatched)&&lift08<3.16f){
            lift08=Mathf.MoveTowards(lift08,3.16f,dt*1.24f);
            GatePose();
            if(lift08>=3.16f){SpotNoise(0,Yard+latch08,.93f);}
        }
        bool safe=Sheltered;
        if(safe&&!inCamp){
            if(p.x>40){Caption(L("07 临时营地   /   安全 · 理智消耗暂停","07  /  Safe zone"),4);notice=7;}
            else if(Has(Unlatched)&&!Has(GateCleared))notice=5;
        }
        inCamp=safe;
        if(safe&&Has(Unlatched)&&!Has(GateCleared)&&p.x<24&&p.z>45f&&motion.ground&&body.height>=Stand-.01f&&!Drinking){
            shift.route|=GateCleared;notice=10;
            Caption(L("08 到达交接区  /  本段完成，可继续探索","08  /  Transfer complete. Free exploration."),8);
        }
        AmbientTick(dt,safe);
    }
}


// Additive poses on the existing imported skeleton. Never drive a second navigation root.
public sealed partial class HdrpWalk {
    static readonly string[] houndJoints={"Bone_28","Bone.001_27","Bone.002_16","Bone.003_15","Bone.005_3","Bone.025_21","Bone.029_26","Bone.026_20","Bone.031_25"};
    static readonly string[] moltJoints={"spine_001_53","spine_003_51","spine_005_1","upper_arm_L_24","upper_arm_R_47","forearm_L_23","forearm_R_46","hand_L_22","hand_R_45"};
    void CacheJoints(Stalker a){
        if(a.kind==0){
            a.emission=new MaterialPropertyBlock();
            a.face=a.rig.root.GetComponentsInChildren<Renderer>(true);
            a.light=new Color[a.face.Length];a.tint=new Color[a.face.Length];
            for(int i=0;i<a.face.Length;i++){
                var m=a.face[i].sharedMaterial;
                a.light[i]=m.GetColor("_EmissiveColor");a.tint[i]=m.GetColor("_BaseColor");
            }
            return;
        }
        if(a.rig.motion==null)return;
        foreach(var b in a.rig.motion.bones)a.rig.joints[b.name]=b;
    }
    void SmileLight(Stalker a,float strength){
        if(a.face==null||pairRun&&strength==a.luminance&&strength>0)return;
        a.luminance=strength;
        for(int i=0;i<a.face.Length;i++){
            var c=a.tint[i]*strength;c.a=a.tint[i].a;
            a.emission.SetColor("_EmissiveColor",a.light[i]*strength);
            a.emission.SetColor("_BaseColor",c);
            a.face[i].SetPropertyBlock(a.emission);
        }
    }
    void Strike(Stalker actor,Vector3 delta){
        if(actor.kind==0||actor.strike>0)return;
        actor.strike=actor.kind==1?.79f:1.04f;
        actor.aim=Flat(delta);actor.beat=2;
        if(!muted)actor.throat.PlayOneShot(foley[5+actor.kind],voiceLevel*.81f);
    }
    void ThreatPose(Stalker a,float dt,float distance){
        if(a.kind==0)return;
        var t=a.rig.root;bool dog=a.kind==1;
        bool stalk=!dog&&a.mode==Drive.Chase&&a.doubleSkin!=null&&a.doubleSkin.change<1;
        bool sniff=dog&&(a.mode==Drive.Investigate||a.mode==Drive.Search||a.mode==Drive.Ambush);
        a.posture=Mathf.MoveTowards(a.posture,sniff||stalk?1:0,dt*3.4f);
        a.sway=Mathf.Repeat(a.sway+dt*4.8f,6.283185f);
        float s=a.posture,w=Mathf.Sin(a.sway);
        float length=dog?.79f:1.04f;
        float p=1-Mathf.Clamp01(a.strike/length);
        float coil=Ease01(p/.2f)*(1-Ease01((p-.2f)/.16f));
        float hit=Ease01((p-.18f)/.25f)*(1-Ease01((p-.49f)/.42f));
        float grip=Ease01((p-.29f)/.24f)*(1-Ease01((p-.68f)/.32f));
        float cross=Ease01((p-.32f)/.27f)*(1-Ease01((p-.63f)/.35f));
        a.strike=Mathf.Max(0,a.strike-dt);
        if(p<1){
            t.localRotation=Quaternion.RotateTowards(t.localRotation,Quaternion.LookRotation(a.aim),dt*590);
            float push=Mathf.Min(.21f,Mathf.Max(0,distance-(dog?1.91f:1.46f))*.31f);
            t.localPosition=a.here+a.aim*(push*hit-.085f*coil)+Vector3.up*(dog?.104f*hit-.035f*coil:-.095f*grip);
        }
        // Allow room for the scaled muzzle at contact, without changing the damage radius.
        if(dog&&distance<1.98f){
            var back=Flat(transform.position-Yard-a.here)*Mathf.Min(.69f,1.98f-distance);
            if(ClearPath(a.here,a.here-back))t.localPosition-=back;
        }
        var keys=dog?houndJoints:moltJoints;
        void Joint(int i,float bend,float yaw=0,float roll=0){
            if(!a.rig.joints.TryGetValue(keys[i],out var bone))return;
            var frame=t.rotation;
            bone.rotation=frame*Quaternion.Euler(bend,yaw,roll)*Quaternion.Inverse(frame)*bone.rotation;
        }
        if(a.rig.motion==null){
            if(pairRun&&grip==0&&hit==0&&coil==0&&s==0)return;
            a.rig.Turn("frontL",-55*hit,0,14*grip);a.rig.Turn("frontR",-68*grip,0,-18*hit);
            a.rig.Turn("crown",s*21+coil*12-14*hit,12*w*s,9*grip);return;
        }
        if(dog){
            Joint(0,-7*hit+5*coil);Joint(1,9*s+8*coil-9*hit);
            Joint(2,11*s-14*hit+13*grip);Joint(3,s*(13+6*w)+9*grip,s*19*w,7*coil);
            Joint(4,-32*hit+20*cross);
            Joint(5,-36*hit+21*coil);Joint(6,-27*hit+17*coil);
            Joint(7,26*coil+18*grip);Joint(8,29*coil+21*grip);
        }else{
            Joint(0,-7*s-9*coil+19*hit);Joint(1,-4*s+14*grip,-24*coil+23*cross);
            Joint(2,5*s-9*hit,w*s*5,18*coil-12*cross);
            Joint(3,-94*hit-14*grip,-17*grip,17*coil);
            Joint(4,-34*hit-66*grip,23*cross,-20*hit);
            Joint(5,-23*coil+29*cross);Joint(6,-34*coil+27*grip);
            Joint(7,-18*grip,13*cross);Joint(8,24*cross,-24*cross);
        }
    }
    void Lure(Stalker a,float distance){
        if(a.kind!=2||a.mode==Drive.Chase||(a.doubleSkin!=null&&a.doubleSkin.change>0)||helpClock>0||subtitleTime>0||Sheltered||distance<7||distance>20)return;
        helpClock=arcDice.Next(32,56);
        bool echo=alternateCall&&secondCall;
        var clip=echo?secondCall:messages[0];alternateCall=!alternateCall;
        a.throat.pitch=1;
        if(!muted)a.throat.PlayOneShot(clip,voiceLevel*.97f);
        a.beat=clip.length+1;subtitleTime=clip.length;
        subtitle=echo?L("远处的人声   /   等一下……我听见你了。","A distant voice   /   Wait... I can hear you."):
            L("远处的人声   /   还有人吗？……求求你，帮帮我。","A distant voice   /   Is anyone still there? Please. I need help.");
    }
    bool CanArrive(int k,Vector3 p){
        if(Refuge(p))return false;
        Vector3 v=Yard+p+Vector3.up*1.36f-eye.transform.position;
        if(v.sqrMagnitude<64)return false;
        // Check head and torso. A missed spawn is retried rather than forced into view.
        for(int j=0;j<3;j++){
            var d=v+Vector3.up*(j==0?0:j==1?-.93f:k==2?1.28f:.36f);
            if(Vector3.Dot(d.normalized,eye.transform.forward)>.27f&&ItemVisible(eye.transform.position+d))return false;
        }
        return true;
    }
    void ScheduleCast(float dt){
        if(Dead)return;
        nextLightSample-=dt;spawnDelay-=dt;biteGuard=Mathf.Max(0,biteGuard-dt);
        if(nextLightSample<=0){
            nextLightSample=.62f;darkLimit=DarkQuota();
            int visible=0;
            foreach(var a in beasts){
                if(a.kind!=0||!a.rig.root.gameObject.activeSelf||a.fadeLeft>0)continue;
                if(visible>=darkLimit||(!practice&&LocalLight(a.here)>=5))Dissolve(a);
                else visible++;
            }
        }
        if(Sheltered)return;
        int smiles=0;
        foreach(var a in beasts)if(a.kind==0&&a.rig.root.gameObject.activeSelf)smiles++;
        for(int i=0;i<beasts.Length;i++){
            var a=beasts[i];int kind=a.kind;
            if(!available[kind]||a.rig.root.gameObject.activeSelf)continue;
            a.retry-=dt;
            if(a.retry>0||entryTime<(kind==0?1:kind==1?20:10))continue;
            if(kind==0&&(smiles>=darkLimit||spawnDelay>0))continue;
            a.retry=2.3f;
            Vector3 center=kind==0?transform.position-Yard:
                kind==1?(i==1?P(-32,0,-1):P(-33,0,45)):(i==2?P(33,0,3):P(36,0,35));
            WakeAt(i,center,false);
            if(kind==0&&a.rig.root.gameObject.activeSelf){smiles++;spawnDelay=1.46f;}
        }
    }
    float fallTime;
    const float FallEnd=1.94f;
    Vector3 fallStart,fallBase;
    Quaternion fallLook,fallLock;
    Stalker assailant;
    readonly List<Renderer> outOfShot=new List<Renderer>();
    void BeginFall(){
        ClearSteps();fallTime=.001f;fallStart=eye.transform.position;fallLook=fallLock=eye.transform.rotation;
        var feet=transform.position;
        fallBase=feet+Vector3.up*.21f;
        if(Physics.Raycast(feet+Vector3.up*.095f,Vector3.down,out var floor,3,~0,QueryTriggerInteraction.Ignore))fallBase=floor.point+Vector3.up*.215f;
        foreach(var r in transform.GetComponentsInChildren<Renderer>(true))if(!r.forceRenderingOff){outOfShot.Add(r);r.forceRenderingOff=true;}
        foreach(var other in beasts)if(other!=null)other.throat.Stop();
        if(assailant!=null){
            var focus=Yard+assailant.here+Vector3.up*(assailant.kind==0?1.57f:2.41f);
            fallLock=Quaternion.LookRotation((focus-fallStart).normalized);
            if(assailant.kind==0)SmileLight(assailant,1);
            else Strike(assailant,feet-Yard-assailant.here);
        }
        if(recorder)recorder.Stop();if(foot)foot.Stop();
        SpotNoise(4,fallStart,.77f);
    }
    void FallTick(float dt){
        if(fallTime<=0||fallTime>=FallEnd)return;
        float before=fallTime;
        fallTime=Mathf.Min(FallEnd,fallTime+dt);
        if(assailant!=null&&assailant.kind==2){
            var a=assailant;
            a.rig.motion?.Tick(dt,0);ThreatPose(a,dt,(transform.position-Yard-a.here).magnitude);
        }
        bool smile=assailant!=null&&assailant.kind==0;
        bool taken=assailant!=null&&assailant.kind==2;
        float impactAt=smile?1.18f:taken?.88f:1.36f;
        float onset=smile?.72f:taken?.24f:.27f;
        float descent=Mathf.InverseLerp(onset,impactAt,fallTime);
        float settle=Mathf.Max(0,fallTime-impactAt);
        float rebound=Mathf.Sin(settle*22)*Mathf.Exp(-settle*10);
        if(before<impactAt&&fallTime>=impactAt)SpotNoise(0,fallBase,1);
        float tug=taken?Mathf.Sin(Mathf.PI*Ease01(fallTime/.49f)):0;
        Vector3 pos=Vector3.Lerp(fallStart,fallBase,descent*descent)+Vector3.up*(rebound*.079f+.034f*tug);
        var turn=Quaternion.Slerp(fallLook,fallLock,Ease01(fallTime/(taken?.14f:.29f)));
        float lift=smile?Ease01(fallTime/.7f)*9:0;
        turn*=Quaternion.Euler(-tug*7-lift,tug*8,-tug*13);
        var gaze=Quaternion.LookRotation(Flat(turn*Vector3.forward));
        var roll=Quaternion.Euler(smile?-19f:taken?-8f:3,taken?-17:6,(smile?38:taken?-57:18)+rebound*6);
        eye.transform.SetPositionAndRotation(pos,Quaternion.Slerp(turn,gaze*roll,Ease01((fallTime-onset)/(impactAt-onset+.10f))));
        // Leave the entire encounter in view through the signal loss.
    }
    void ResetFall(){
        foreach(var r in outOfShot)if(r)r.forceRenderingOff=false;
        EndDropout();outOfShot.Clear();assailant=null;fallTime=deadClock=0;
    }
}


public sealed partial class HdrpWalk {
    float shadowDelay;
    Vector3 shadowStart,shadowEnd;
    Skeleton shadowWalk;
    void StartIncident(int id){
        dramaTimer=arcDice.Next(24,46);eventId=lastEvent=id;beatClock=0;knock=0;footCount=0;shadowDelay=0;
        if(id==0)footCount=6;
        if(id==1||id==2)SpotNoise(4,Yard+P(31,2.5f,55),.9f);
        if(id==7){FindLatch();return;}
        if(id<5)return;
        // A noninteractive copy of the supplied model, never a second collidable enemy.
        if(!available[2]){eventId=-1;return;}
        var f=Flat(eye.transform.forward);var r=Vector3.Cross(Vector3.up,f);
        var p=transform.position-Yard+f*11.5f;p.y=BasinBed(p);
        if(id==8){
            if(!AroundCorner(out shadowStart,out shadowEnd)){eventId=-1;dramaTimer=6;return;}
            r=Flat(shadowEnd-shadowStart);
        }else if(!InsideDock(p)||!Sight(p,transform.position-Yard)||!ClearPath(p-r*3,p+r*3)){eventId=-1;return;}
        if(!runner){
            runner=UnityEngine.Object.Instantiate(beasts[2].rig.root,depot);
            var src=beasts[2].rig.motion;
            if(src!=null){
                Transform Find(Transform t,string id){
                    if(t.name==id)return t;
                    foreach(Transform child in t){var x=Find(child,id);if(x)return x;}return null;
                }
                var pose=Array.ConvertAll(src.bones,b=>Find(runner,b.name));
                if(Array.TrueForAll(pose,b=>b!=null))shadowWalk=new Skeleton{bones=pose,clips=src.clips};
            }
            runner.name="Afterimage / missing worker";runner.localScale=Vector3.one*.94f;
            foreach(var render in runner.GetComponentsInChildren<Renderer>(true)){
                render.sharedMaterial=inks["tar"];render.shadowCastingMode=ShadowCastingMode.Off;
            }
        }
        if(id!=8){shadowStart=id==5?p:p-r*3;shadowEnd=id==5?p:p+r*3;}
        runner.SetLocalPositionAndRotation(shadowStart,Quaternion.LookRotation(id==5?-f:r));
        runner.gameObject.SetActive(true);
    }
    void SecondStep(){
        if(eventId!=0||footCount<=0||shadowDelay>0)return;
        echoAt=transform.position-transform.forward*3.8f+transform.right*.55f;
        shadowDelay=.185f;footCount--;
    }
    void AmbientTick(float dt,bool safe){
        if(eventId<0){
            if(safe||subtitleTime>0||bagOpen||Pursued()||(dramaTimer-=dt)>0)return;
            int id=arcDice.Next(9);if(PairFollower&&id>=1&&id<=3)id=7;Vector3 p=transform.position-Yard;
            if((id==1||id==2)&&(p-P(31,0,55)).sqrMagnitude>24*24)id=4;
            if(id==3&&(p.z<42||shift.stage!=0))id=0;
            if(id==5&&!recording)id=8;
            if(id==lastEvent)id=(id==4?7:4);
            StartIncident(id);return;
        }
        beatClock+=dt;float u=beatClock;bool stop=safe;
        switch(eventId){
        case 0:
            if(shadowDelay>0&&(shadowDelay-=dt)<=0&&!muted){
                echoFoot.transform.position=echoAt;echoFoot.pitch=.92f;
                echoFoot.PlayOneShot(soles[arcDice.Next(6)],gait*.45f);
            }
            stop|=u>9||footCount<=0&&shadowDelay<=0;break;
        case 1:case 2:
            var p=transform.position-Yard;
            bool guard=Mathf.Abs(p.z-55)<2.61f&&Mathf.Abs(p.x-31)<1.38f;
            float to=guard||safe||u>6.7f?3.24f:eventId==1?1.34f:0;
            doorLift=Mathf.MoveTowards(doorLift,to,dt*(guard?6.5f:1.07f));
            GatePose();
            if(knock==0&&doorLift<2.5f)knock++;
            if(knock==1&&doorLift<=to+.04f&&to<2){knock++;SpotNoise(0,Yard+P(31,1,55),1);}
            stop=doorLift>3.23f&&(u>6.7f||guard||safe);
            break;
        case 3:
            if(shift.stage!=0){stop=true;break;}
            stop|=u>5.6f;
            for(int j=0;j<rowLights.Count;j++){
                int n=transform.position.x>0?j:rowLights.Count-1-j;
                bool on=u<n*.32f||u>5.44f-n*.23f;
                if(rowLights[j].enabled!=on)SpotNoise(2,rowLights[j].transform.position,.72f);
                rowLights[j].enabled=on;
                foreach(var r in rowGlass)if(r&&Mathf.Abs(r.bounds.center.x-rowLights[j].transform.position.x)<3)r.enabled=on;
            }
            if(stop)Distribute(shift.stage==0?6:0,true);
            break;
        case 4:
            if(knock<6&&u>knock*.395f){
                var pos=transform.position+Vector3.up*2.85f+transform.right*(knock*1.83f-4.8f);
                SpotNoise(knock%3==0?4:2,pos,.85f);knock++;
            }
            stop|=knock>=6;break;
        case 7:
            if(!safe&&knock<taps.Length&&u>=taps[knock]){
                SpotNoise(0,Yard+tapping+Vector3.up*(knock%2)*.16f,knock==2?.91f:.54f);knock++;
            }
            stop|=knock>=taps.Length;break;
        case 8:
            if(runner){
                if(u<.32f&&Vector3.Dot(eye.transform.forward,Flat(Yard+shadowStart-transform.position))>.96f)beatClock=.32f;
                var slide=Ease01((u-.32f)/.62f);
                runner.localPosition=Vector3.Lerp(shadowStart,shadowEnd,slide);
                shadowWalk?.Tick(dt,slide>0?4.3f:0);
            }
            stop|=u>.96f;break;
        default:
            if(eventId==6)shadowWalk?.Tick(dt,4.85f);
            if(runner)runner.localPosition=Vector3.Lerp(shadowStart,shadowEnd,Mathf.Clamp01(u/1.22f));
            stop|=eventId==5?(!recording||u>1.85f):u>1.22f;
            break;
        }
        if(stop){dramaTimer=arcDice.Next(24,46);if(runner)runner.gameObject.SetActive(false);eventId=-1;}
    }
}



// A ticket contains plain gameplay data only. Never keep a GameObject, camera,
// mesh, resource, MonoBehaviour or delegate from the outgoing scene here.
public sealed partial class HdrpWalk {
    public Material reelSurface,reelLamp;
    Material Surface=>reelSurface?reelSurface:GameObject.Find("Rubber skirting").GetComponent<Renderer>().sharedMaterial;
    Material Emitter=>reelLamp?reelLamp:GameObject.Find("Prismatic diffuser").GetComponent<Renderer>().sharedMaterial;
    enum Journey { Cross, Test, Back, Recover }
    sealed class Ticket {
        public bool folded;
        public Journey job;
        public int id,request,san,tab;
        public bool practice,quiet,oldDeck,oldSip,oldOff,drank,off,coordinates;
        public bool[] oldNotes,notes;
        public float timer;
        public Vector3 oldHome,home;
        public Bookmark original,current;
        public ShiftState spare,state;
    }
    static bool boost;
    float displayHint;
    string PictureMode=>boost?L("F2   流畅   1920 × 1200","F2   Smooth   1920 × 1200"):L("F2   清晰   2560 × 1600","F2   Native   2560 × 1600");
    void SizeView(){
#if !UNITY_EDITOR
        int width=boost?1920:2560,height=boost?1200:1600;
        if(Screen.fullScreenMode!=FullScreenMode.FullScreenWindow||Screen.width!=width||Screen.height!=height)
            Screen.SetResolution(width,height,FullScreenMode.FullScreenWindow);
#endif
    }
    void ToggleView(){
        boost=!boost;SizeView();displayHint=Time.unscaledTime+2.1f;
        samples=0;seconds=fps=0;HDCamera.GetOrCreate(eye).Reset();
    }
    static Ticket arriving;
    bool leaving;
    float drop,land;
    Vector3 takeEye;
    Quaternion takeLook;
    float focal;
    static string EntryPath=>System.IO.Path.Combine(Application.isBatchMode?Application.temporaryCachePath:Application.persistentDataPath,"crossdock-entry-v2.json");
    public static bool EntryIsDock(){
        if(forceFresh)return false;
        try{
            var file=new System.IO.FileInfo(EntryPath);
            if(!file.Exists||file.Length>200000)return false;
            var s=JsonUtility.FromJson<CrossingSave>(System.IO.File.ReadAllText(file.FullName));
            return s!=null&&(s.version==2||s.version==3)&&s.deck;
        }catch(Exception){return false;}
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void FreshProcess(){arriving=null;forceFresh=false;gate=default;boost=false;}
    Bookmark Here()=>new Bookmark{position=transform.position,facing=transform.rotation,
        pitch=pitch,stride=stride,tapeTime=elapsed,route=path,sanity=sanity,sectors=stream,
        posture=motion,bodyHeight=body.height,recording=recording,torch=wantsTorch,stats=monitor,pin=pinSan};
    void Send(Journey job,bool deck,int id=0,int request=-1){
        if(leaving)return;
        var current=Here();
        arriving=new Ticket{job=job,id=id,request=request,folded=job==Journey.Cross&&crossing==Slip.Fold,tab=mapPage,san=testSAN,coordinates=coordinates,quiet=muted,
            current=current,home=homePoint,off=serviceOff,drank=drank,notes=kit?.CopyNotes(),state=shift,
            practice=practice||job==Journey.Test,original=practice?bookmark:current,oldDeck=practice?keepDeck:inDepot,
            oldSip=practice?keepDrank:drank,oldOff=practice?restoreService:serviceOff,
            oldNotes=practice?originalNotes:kit?.CopyNotes(),oldHome=practice?keepHome:homePoint,
            timer=practice?keepDeckTime:clockDeck,spare=practice?reserve:shift};
        leaving=true;AudioListener.pause=false;Save();
        ReelTitle.Change(deck);
    }
    void Receive(Ticket t){
        SetSessionMute(t.quiet);mapPage=t.tab;testSAN=t.san;coordinates=t.coordinates;
        practice=t.practice;
        if(practice){
            bookmark=t.original;keepDeck=t.oldDeck;keepDrank=t.oldSip;keepHome=t.oldHome;
            keepDeckTime=t.timer;restoreService=t.oldOff;reserve=t.spare;originalNotes=t.oldNotes;
        }
        if(t.job==Journey.Test){
            BeginPractice(t.id);
            if(blocked){ReturnToRun();return;}
            AfterTest(t.request);return;
        }
        if(t.job==Journey.Back){ReturnToRun();return;}
        var b=t.current;
        shift=t.state;homePoint=t.home;drank=t.drank;serviceOff=t.off;stream=b.sectors;
        kit?.LoadNotes(t.notes);
        ShowWorld();ShowSector();body.enabled=false;Physics.SyncTransforms();
        if(t.job==Journey.Recover){
            MoveObserver(b);Caption(L("出口受阻，已退回原处。","Exit blocked."));return;
        }
        var dest=inDepot?Spot(t.id):VerifiedReturn(homePoint);
        if(!SafeLanding(dest)){
            t.job=Journey.Recover;arriving=t;leaving=true;ReelTitle.Change(!inDepot);return;
        }
        var saved=new Bookmark{position=dest,facing=Quaternion.identity,torch=b.torch,pin=b.pin,
            stats=b.stats,bodyHeight=Stand,route=b.route,sectors=stream,sanity=b.sanity};
        saved.sanity.Tick(inDepot?Sanity.Zone.Depot:Sanity.Zone.Hall,0,false);
        MoveObserver(saved);notice=5;
        crossing=t.folded?Slip.Fold:Slip.None;
        focal=eye.fieldOfView;land=.001f;LandShot(0);
        if(LanPair.Active){Caption(L("LEVEL 1   /   已进入共享仓库","LEVEL 1  /  Shared warehouse"),3);return;}
        if(!practice){
            bool ok=WriteCheckpoint();
            Caption((inDepot?L("LEVEL 1   /   宜居地带 · "+District(),"LEVEL 1  /  "+District()):L("LEVEL 0   /   你又回来了","LEVEL 0   /   Again"))+
                (ok?L("    ·    已存档","    /    Saved"):L("    ·    未存档","    /    Not saved")),5);
        }
    }
    void AfterTest(int request){
        if(blocked||!practice||!inDepot)return;
        if(request==160){shift.bag=new[]{1,1,1,1,1,1};shift.chalkSpent=0;shift.battery=25;shift.blood=54;shift.hunger=60;Toast(L("按 B 打开挎包","Press B for supplies"));}
        else if(request>=161&&request<=163)DrillActor(request-161);
        else if(request==143)SwitchDrill(true);
    }
    void StartDrop(){
        if(pairRun&&inDepot){hold=0;return;}
        if(leaving||drop>0||land>0)return;
        if(!inDepot)homePoint=ReturnPoint(nearCut);
        takeEye=eye.transform.localPosition;takeLook=eye.transform.localRotation;focal=eye.fieldOfView;
        drop=.001f;usingSeam=true;hold=0;
        if(!muted&&twist)foot.PlayOneShot(twist,.62f*gait);
    }
    bool CutFrame(){
        if(leaving)return true;
        float dt=Mathf.Min(.045f,Time.unscaledDeltaTime);
        if(land>0){LandShot(dt);return true;}
        if(drop<=0)return false;
        if(crossing==Slip.Fold){FoldShot(dt);return true;}
        float old=drop;drop+=dt;
        float slip=Ease01(drop/.32f),fall=Ease01((drop-.18f)/.76f);
        var head=eye.transform;
        head.localPosition=takeEye+P(.056f*fall,.063f*slip-1.08f*fall*fall,.051f*slip);
        head.localRotation=takeLook*Quaternion.Euler(-6*slip+59*fall,4*fall,(inDepot?1:-1)*(6*slip+23*fall*fall));
        eye.fieldOfView=focal+13*fall;
        if(membrane)membrane.SetFloat("_Seconds",phaseTime+drop);
        if(old<.55f&&drop>=.55f&&!muted&&staticBurst)staticBurst.PlayOneShot(staticBurst.clip,.56f*hum);
        if(drop>=1.04f)Send(Journey.Cross,!inDepot,nearCut);
        return true;
    }
    void LandShot(float dt){
        float prev=land;land+=dt;
        if(crossing==Slip.Fold){
            float sway=1-Ease01(land/.78f);
            eye.transform.localPosition=P(.03f*sway,1.62f-.052f*sway,0);
            eye.transform.localRotation=Quaternion.Euler(4*sway,0,-2*sway);
            eye.fieldOfView=focal+4*sway;
            if(prev<.32f&&land>=.32f&&!muted)foot.PlayOneShot(Sole(true),.71f*gait);
            if(land>=.78f){land=0;crossing=Slip.None;eye.fieldOfView=focal;HeadPose();}
            return;
        }
        float hit=Ease01(land/.21f),rise=Ease01((land-.37f)/.92f);
        float ring=land>.19f?Mathf.Sin((land-.19f)*24)*Mathf.Exp(-8*(land-.19f)):0;
        float weight=(.54f+.46f*hit)*(1-rise);
        eye.transform.localPosition=P(.063f*weight,1.62f-1.17f*weight+.135f*ring,.035f*weight);
        eye.transform.localRotation=Quaternion.Euler(31*weight-7*ring,0,(inDepot?1:-1)*(22*weight+4*ring));
        eye.fieldOfView=focal+7*weight;
        if(prev<.19f&&land>=.19f&&!muted){
            foot.PlayOneShot(Sole(false),.94f*gait);
            if(railKnock)foot.PlayOneShot(railKnock,.34f*gait);
        }
        if(land>=1.3f){land=0;eye.fieldOfView=focal;HeadPose();}
    }
    bool CutMask(float w,float h){
        if(drop<=0&&land<=0&&!leaving)return false;
        float alpha=leaving?1:drop>0?(crossing==Slip.Fold?FoldShade():.5f+.5f*Ease01((drop-.4f)/.48f)):1-Ease01(land/.56f);
        Fill(0,0,w,h,new Color(0,0,0,alpha));
        return true;
    }
}


// Keep the imported mesh for close inspection. Only compact very dense, opaque,
// single-material patches (fur); both copies use the same bones and bind poses.
public sealed partial class HdrpWalk {
    sealed class DetailBand {
        public SkinnedMeshRenderer skin;
        public Mesh original, distant;
    }
    readonly Dictionary<Mesh,Mesh> distantSkins=new Dictionary<Mesh,Mesh>();
    Mesh FurAtRange(Mesh src) {
        if(distantSkins.TryGetValue(src,out var cached))return cached;
        var verts=src.vertices;var n=src.normals;var uv=src.uv;var tan=src.tangents;var weights=src.boneWeights;
        if(n.Length!=verts.Length||weights.Length!=verts.Length||tan.Length!=verts.Length||uv.Length!=verts.Length)return src;
        var cell=new Dictionary<Vector3Int,int>(verts.Length/3);
        var index=new int[verts.Length];
        int count=0;
        for(int i=0;i<verts.Length;i++){
            var key=Vector3Int.RoundToInt(verts[i]*144f);
            if(!cell.TryGetValue(key,out int dst)){
                cell[key]=dst=count++;
                verts[dst]=verts[i];n[dst]=n[i];uv[dst]=uv[i];tan[dst]=tan[i];weights[dst]=weights[i];
            }
            index[i]=dst;
        }
        int[] face=src.triangles;int kept=0;
        for(int j=0;j<face.Length;j+=3){
            int a=index[face[j]],b=index[face[j+1]],c=index[face[j+2]];
            if(a==b||a==c||b==c)continue;
            face[kept++]=a;face[kept++]=b;face[kept++]=c;
        }
        if(kept<300||kept>face.Length*.83f)return src;
        Array.Resize(ref verts,count);Array.Resize(ref n,count);Array.Resize(ref tan,count);
        Array.Resize(ref uv,count);Array.Resize(ref weights,count);Array.Resize(ref face,kept);
        var m=Keep(new Mesh{name=src.name+" / range",indexFormat=count>65534?IndexFormat.UInt32:IndexFormat.UInt16});
        m.vertices=verts;m.normals=n;m.uv=uv;m.tangents=tan;m.triangles=face;
        m.bindposes=src.bindposes;m.boneWeights=weights;m.bounds=src.bounds;
        distantSkins.Add(src,m);return m;
    }
    void PrepareRanges(Stalker actor){
        foreach(var r in actor.rig.root.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
            var m=r.sharedMesh;
            if(!m||m.vertexCount<22000||m.subMeshCount!=1||m.bounds.size.magnitude>1.08f||r.sharedMaterial.renderQueue>2500)continue;
            var far=FurAtRange(m);
            if(far!=m)actor.ranges.Add(new DetailBand{skin=r,original=m,distant=far});
        }
    }
    void RangeTick(Stalker a,float sq){
        bool far=sq>(a.distant?3.25f*3.25f:3.95f*3.95f);
        if(far==a.distant)return;
        foreach(var d in a.ranges){
            var bounds=d.skin.localBounds;
            d.skin.sharedMesh=far?d.distant:d.original;d.skin.localBounds=bounds;
        }
        a.distant=far;
    }

    // Project the whole rack footprint through the two actual freight entrances.
    // No collision, light state, or shadow caster is lost behind the concrete.
    sealed class StockRow{
        public Bounds bounds;public Renderer[] parts;public bool hidden;
    }
    readonly List<StockRow> stockRows=new List<StockRow>();
    void RememberRow(Transform root){
        var parts=root.GetComponentsInChildren<Renderer>();
        if(parts.Length==0)return;
        var b=parts[0].bounds;
        foreach(var part in parts)b.Encapsulate(part.bounds);
        b.Expand(.84f);stockRows.Add(new StockRow{parts=parts,bounds=b});
    }
    Vector3 lastStockView=Vector3.one*999;
    static bool Through(float from,float across,float wall,float opening,float radius,float a,float b,float c,float d){
        // Eye is on the low side of the plane; the four corners bound the projection.
        float s=(wall-from)/(a-from),t=(wall-from)/(b-from);
        float lo=Mathf.Min(Mathf.Lerp(across,c,s),Mathf.Lerp(across,c,t));
        float hi=Mathf.Max(Mathf.Lerp(across,d,s),Mathf.Lerp(across,d,t));
        return lo<=opening+radius&&hi>=opening-radius;
    }
    void StockVisibility(){
        var p=eye.transform.position-Yard;
        if((p-lastStockView).sqrMagnitude<.04f)return;
        lastStockView=p;
        foreach(var row in stockRows){
            var lo=row.bounds.min-Yard;var hi=row.bounds.max-Yard;
            bool seen=(p.x>=10.55f&&p.z<=15.45f)||
                (p.x<11&&Through(p.x,p.z,11,0,3.15f,lo.x,hi.x,lo.z,hi.z))||
                (p.z>15&&Through(-p.z,p.x,-15,33,3.65f,-hi.z,-lo.z,lo.x,hi.x));
            if(seen!=row.hidden)continue;
            row.hidden=!seen;
            foreach(var r in row.parts){
                if(r.shadowCastingMode==ShadowCastingMode.Off)r.forceRenderingOff=!seen;
                else r.shadowCastingMode=seen?ShadowCastingMode.On:ShadowCastingMode.ShadowsOnly;
            }
        }
    }
    Vector3[] circuitPos,coatPos;
    float[] radiusSq;
    void CacheFixtures(){
        circuitPos=new Vector3[circuits.Count];radiusSq=new float[circuits.Count];
        for(int i=0;i<circuits.Count;i++){
            var lamp=circuits[i];circuitPos[i]=lamp.transform.position;radiusSq[i]=lamp.range*lamp.range;
        }
        coatPos=new Vector3[dockLighting.Count];
        for(int i=0;i<coatPos.Length;i++)coatPos[i]=dockLighting[i].transform.position;
    }
    float[] tileHeight;
    int[] marks;
    int flood,flowEnd=-1,headFlow,tailFlow;
    readonly Collider[] gridHits=new Collider[4];
    void SampleGrid(int x0,int z0,int x1,int z1){
        Physics.SyncTransforms();flowEnd=-1;
        for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++){
            int i=z*NX+x;var at=Tile(i);tileHeight[i]=at.y;walkMap[i]=0;
            if(!InsideDock(at)||Refuge(at))continue;
            var p=at+Yard;
            int n=Physics.OverlapCapsuleNonAlloc(p+Vector3.up*.445f,p+Vector3.up*1.61f,.38f,gridHits,~0,QueryTriggerInteraction.Ignore);
            if(n==0||(n==1&&gridHits[0]==body))walkMap[i]=1;
        }
    }
    void Survey(){
        if(walkMap!=null||!inDepot||!depot||!depot.gameObject.activeInHierarchy)return;
        walkMap=new byte[NX*NZ];marks=new int[NX*NZ];tileHeight=new float[NX*NZ];
        SampleGrid(1,1,NX-2,NZ-2);
    }
    void DoorGrid(int x,int z){
        if(walkMap==null)return;
        int mid=TileId(P(x,0,z));
        SampleGrid(mid%NX-5,mid/NX-5,mid%NX+5,mid/NX+5);
        foreach(var a in beasts)if(a!=null)a.think=0;
    }
    bool FlowTo(int start,int end){
        if(end!=flowEnd){
            if(++flood==int.MaxValue){Array.Clear(marks,0,marks.Length);flood=1;}
            headFlow=0;tailFlow=1;fifo[0]=flowEnd=end;routeFrom[end]=end;marks[end]=flood;
        }
        while(headFlow<tailFlow&&marks[start]!=flood){
            int i=fifo[headFlow++];
            foreach(int delta in offsets){
                int n=i+delta;
                if(walkMap[n]==0||marks[n]==flood||Mathf.Abs(tileHeight[n]-tileHeight[i])>.22f)continue;
                marks[n]=flood;routeFrom[n]=i;fifo[tailFlow++]=n;
            }
        }
        return marks[start]==flood;
    }
}

public sealed partial class HdrpWalk {
    readonly List<HDAdditionalLightData> atlasLights=new List<HDAdditionalLightData>(2);
    float atlasWait;
    void CheckAtlas(float dt){
        if(atlasLights.Count==0||shift.stage!=0)return;
        if((atlasWait+=dt)<1)return;
        atlasWait=0;
        // Preserve shadows on render profiles whose cache has no free slot.
        for(int i=atlasLights.Count-1;i>=0;i--){
            var hd=atlasLights[i];
            if(!hd||!hd.isActiveAndEnabled||!hd.GetComponent<Light>().enabled)continue;
            if(HDCachedShadowManager.instance.LightHasBeenPlacedInAtlas(hd))continue;
            hd.shadowUpdateMode=ShadowUpdateMode.EveryFrame;hd.alwaysDrawDynamicShadows=false;
            atlasLights.RemoveAt(i);
        }
    }
}


// A decoy remembers only in-game footstep clips and intervals, never microphone input.
public sealed partial class HdrpWalk {
    AudioClip secondCall;
    bool alternateCall;
    readonly AudioClip[] answerClip=new AudioClip[4];
    readonly float[] answerBeat=new float[4];
    float senseTime,answerAt,answerRest;
    int answerCount,answerNext;
    Stalker imitator;
    AudioSource borrowedBoot;
    void ClearSteps(){
        answerCount=answerNext=0;imitator=null;
        if(borrowedBoot)borrowedBoot.Stop();
    }
    void BorrowStep(AudioClip clip){
        if(!inDepot||Sheltered||bagOpen||answerNext!=0||senseTime<answerRest||radioId!=0||Pursued())return;
        if(imitator==null){
            float best=18*18;
            foreach(var a in beasts){
                if(a.kind!=2||a.mode!=Drive.Stalk||!a.rig.root.gameObject.activeInHierarchy)continue;
                float d=(transform.position-Yard-a.here).sqrMagnitude;
                if(d<best){imitator=a;best=d;}
            }
        }
        if(imitator==null)return;
        if(answerCount!=0&&senseTime-answerBeat[answerCount-1]>1.3f)answerCount=0;
        answerClip[answerCount]=clip;answerBeat[answerCount++]=senseTime;
        if(answerCount==4){answerNext=1;answerAt=senseTime+.59f;}
    }
    void AnswerSteps(float dt){
        senseTime+=dt;
        if(imitator==null)return;
        if(muted||bagOpen||Sheltered||radioId!=0||Pursued()||imitator.mode!=Drive.Stalk||
            !imitator.rig.root.gameObject.activeInHierarchy){ClearSteps();return;}
        if(answerNext==0&&answerCount==1&&senseTime>answerBeat[0]+1.3f){ClearSteps();return;}
        if(answerNext==0&&answerCount>=2&&senseTime>answerBeat[answerCount-1]+.81f){
            answerNext=1;answerAt=senseTime;
        }
        if(answerNext==0||senseTime<answerAt)return;
        if(!borrowedBoot)borrowedBoot=Channel("Borrowed rhythm",23);
        borrowedBoot.transform.position=Yard+imitator.here+Vector3.up*.13f;
        borrowedBoot.pitch=.952f;
        borrowedBoot.PlayOneShot(answerClip[answerNext-1],gait*.72f);
        if(answerNext<answerCount){
            answerAt+=answerBeat[answerNext]-answerBeat[answerNext-1];answerNext++;
        }else{answerCount=answerNext=0;imitator=null;answerRest=senseTime+4.7f;}
    }
    // The hound can only extrapolate its LAST sighting. Prefer a reachable
    // junction in the direction of travel, not the current unseen target.
    Vector3 Funnel(Stalker a){
        var forward=Flat(a.last-a.here);float best=9999;var choice=a.last;
        foreach(var corner in walks){
            var offset=corner-a.last;
            float cost=offset.sqrMagnitude-Vector3.Dot(forward,offset)*4;
            if(cost>100||cost>=best||Refuge(corner))continue;
            if(!Route(a.here,corner,out var step))continue;
            choice=corner;best=cost;
        }
        if(best<9999)return choice;
        int id=Closest(a.last+forward*2.3f+Vector3.Cross(Vector3.up,forward)*1.6f);
        return id<0?a.last:Tile(id);
    }
    bool Tail(Stalker a,Vector3 you,Vector3 delta,float dist,bool sightLine){
        if(a.kind!=2||a.mode==Drive.Chase||a.mode==Drive.Withdraw||Sheltered)return false;
        if(!sightLine||dist>18){
            if(a.mode==Drive.Stalk){a.mode=Drive.Investigate;a.forget=3.4f;}
            return false;
        }
        if(dist<6.2f)return false;
        a.mode=Drive.Stalk;a.last=you;
        var heading=Flat(eye.transform.forward);
        if(Vector3.Dot(heading,-Flat(delta))>.79f){
            a.next=a.here;a.rig.root.localRotation=Quaternion.LookRotation(Flat(delta));return true;
        }
        var flank=you-heading*3.24f+Vector3.Cross(Vector3.up,heading)*1.14f;
        var id=Closest(flank);
        a.goal=id<0?you:Tile(id);
        return false;
    }
    readonly static float[] taps={.03f,.24f,1.43f,2.18f,2.39f};
    Vector3 tapping;
    void FindLatch(){
        var p=transform.position-Yard;
        tapping=P(46.6f,1.51f,56);
        if((p-P(31,1,48)).sqrMagnitude<(p-tapping).sqrMagnitude)tapping=P(31,1.64f,48);
        if(lift08<1&&(p-P(20,1,43)).sqrMagnitude<(p-tapping).sqrMagnitude)tapping=P(20,1.48f,43);
        if((p-tapping).sqrMagnitude>16*16){
            // In other rooms use the first actual wall beside the listener.
            var dir=Flat(eye.transform.right);
            if(!Physics.Raycast(eye.transform.position,dir,out var hit,13,~0,QueryTriggerInteraction.Ignore)&&
                !Physics.Raycast(eye.transform.position,-dir,out hit,13,~0,QueryTriggerInteraction.Ignore)){
                eventId=-1;dramaTimer=5;return;
            }
            tapping=hit.point-Yard+hit.normal*.07f;
        }
    }
    bool AroundCorner(out Vector3 open,out Vector3 hidden){
        open=hidden=default;
        var p=transform.position-Yard;
        var f=Flat(eye.transform.forward);
        for(int i=0;i<6;i++){
            var dir=Quaternion.Euler(0,(i%2==0?1:-1)*(26+8*(i/2)),0)*f;
            for(int j=0;j<4;j++){
                var q=p+dir*(7+j*2.15f);q.y=BasinBed(q);
                if(!InsideDock(q)||Refuge(q)||!Sight(p,q))continue;
                for(int s=-1;s<=1;s+=2){
                    var rim=q+Vector3.Cross(Vector3.up,dir)*(s*2.85f);
                    if(!InsideDock(rim)||Refuge(rim)||Sight(p,rim)||!ClearPath(q,rim))continue;
                    if(Physics.CheckCapsule(q+Yard+Vector3.up*.47f,q+Yard+Vector3.up*1.6f,.35f,~0,QueryTriggerInteraction.Ignore))continue;
                    if(Sight(p,Vector3.Lerp(q,rim,.8f)))continue;
                    open=q;hidden=rim;return true;
                }
            }
        }
        return false;
    }
    // Trip the most distant circuit first, with a relay sound anchored to
    // the closest actual fixture of that circuit. Re-energising uses Distribute.
    bool reverseTrip;
    int TripBank(float x){
        int n=Mathf.Clamp(Mathf.FloorToInt((x+55)/18.34f),0,5);
        return shift.stage==1&&reverseTrip?5-n:n;
    }
    void RollingTrip(){
        int banks=Mathf.Clamp(Mathf.CeilToInt(shift.timer/.84f)-1,0,6);
        if(previousBank%10==banks)return;
        Vector3 from=eye.transform.position;
        float nearest=float.MaxValue;
        for(int i=0;i<circuitPos.Length;i++){
            var pos=circuitPos[i];if(TripBank(pos.x)!=banks)continue;
            float ds=(pos-eye.transform.position).sqrMagnitude;
            if(ds>=nearest)continue;
            nearest=ds;from=pos;
        }
        if(nearest<float.MaxValue)SpotNoise(2,from,.85f);
        Distribute(banks,true);
    }

    float breathAngle,breathLoad,clothSnap;
    void SuitCycle(float dt){
        float injury=Mathf.InverseLerp(64,9,shift.blood);
        float danger=Pursued()?.31f:0;
        var drive=Mathf.Max(Mathf.InverseLerp(1.9f,4.05f,travelSpeed),danger)+.44f*injury;
        breathLoad=Mathf.MoveTowards(breathLoad,Mathf.Min(1,drive),dt*(breathLoad<drive?1.17f:.18f));
        breathAngle=Mathf.Repeat(breathAngle+dt*(1.73f+2.85f*breathLoad),Mathf.PI*2);
        clothSnap=Mathf.MoveTowards(clothSnap,0,dt*7.2f);
    }
    void Shoulder(float swing,float bob,float run,float pace){
        if(Drinking||bagOpen||motion.side||usingSeam||impact>0||drop>0||land>0)return;
        float amplitude=recording?.31f:1;
        float air=Mathf.Sin(breathAngle)*(.0017f+.0046f*breathLoad);
        float jolt=bruise*bruise;
        var cam=eye.transform;
        cam.localPosition+=amplitude*P(.0055f*swing,air+.013f*run*(.57f*pace-bob)-jolt*.032f,0);
        cam.localRotation*=Quaternion.Euler(amplitude*(air*28+run*bob*.24f+jolt*2.84f),0,amplitude*(-swing*(.12f+.32f*run)+jolt*3.37f));
    }
}


// Typography and tape markings continue the opening reel. The game remains
// visible behind the pause sheet; no extra scene, camera, blur or render target.
public sealed partial class HdrpWalk {
    Font reelFace;
    Texture2D curtainShade,bagShade;
    static readonly Color Chalk=new Color(.958f,.934f,.86f);
    static readonly Color Marginal=new Color(.745f,.734f,.674f);
    static readonly Color Brass=new Color(.89f,.676f,.365f);
    static readonly Color Thread=new Color(.95f,.895f,.758f,.22f);
    void Wash(float x,float y,float w,float h,float opacity,bool rising=false){
        if(Event.current.type!=EventType.Repaint)return;
        if(!curtainShade){
            curtainShade=Keep(new Texture2D(256,1,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp});
            for(int i=0;i<256;i++)curtainShade.SetPixel(i,0,new Color(.036f,.038f,.037f,1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(83,255,i))));
            curtainShade.Apply(false,true);
            bagShade=Keep(new Texture2D(1,256,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp});
            for(int i=0;i<256;i++)bagShade.SetPixel(0,i,new Color(.024f,.028f,.027f,1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(119,255,i))));
            bagShade.Apply(false,true);
        }
        var old=GUI.color;
        GUI.color=new Color(1,1,1,opacity);
        GUI.DrawTexture(new Rect(x,y,w,h),rising?bagShade:curtainShade);
        GUI.color=old;
    }
    void PrintTitle(float x,float y,float width,float height,string txt,int size){
        if(!reelFace)reelFace=Keep(Font.CreateDynamicFontFromOSFont(new[]{"STZhongsong","SimSun","Georgia"},54));
        var old=label.font;if(reelFace&&(!chinese||reelFace.HasCharacter('暂')))label.font=reelFace;
        TextAt(x,y,width,height,txt,size,Chalk);label.font=old;
    }
    void PauseSheet(float w,float h){
        Fill(0,0,w,h,new Color(.008f,.009f,.010f,.32f));Wash(0,0,Mathf.Min(w,1320),h,.98f);
        float x=Mathf.Max(80,w*.081f),y=(h-904)/2;
        Fill(x,y+13,24,2,Brass);
        TextAt(x+39,y,580,29,inDepot?"01     /     C R O S S D O C K":"00     /     L I G H T   R O O M",15,Brass);
        PrintTitle(x-5,y+43,530,102,L("已暂停","Paused"),64);
        TextAt(x+1,y+155,545,32,RegionTitle()+"     /     "+L("理智","SAN")+"  "+sanity.Points.ToString("0.0")+"     −"+Sanity.PerMinute(sanity.Current)+L(" / 分"," / min"),17,Marginal);
        Fill(x,y+208,505,1,Thread);
        bool Command(float top,string text,string key,bool main=false){
            var rect=new Rect(x,y+top,505,54);
            bool hot=rect.Contains(Event.current.mousePosition);
            if(hot||main)Fill(x-20,rect.y+22,hot?10:5,hot?10:6,Brass);
            TextAt(x+(hot?6:0),rect.y,397,54,text,main?29:22,hot?Brass:Chalk);
            TextAt(x+301,rect.y,204,54,key,16,hot||main?Brass:Marginal,TextAnchor.MiddleRight);
            return GUI.Button(rect,GUIContent.none,GUIStyle.none);
        }
        bool resume=Command(228,L("继续探索","Resume"),"ESC",true);
        bool back=practice&&Command(288,L("返回原探索","Return to run"),"");
        bool tools=pairRun?Command(288,L("离开联机","Leave co-op"),""):Command(practice?344:288,gate.Unlocked?L("作弊菜单","Practice"):L("输入指令","Console"),gate.Unlocked?"F8":"/");
        bool exit=Command(practice?400:344,L("退出游戏","Quit"),"");
        float row=practice?475:430;
        Fill(x,y+row,505,1,Thread);
        if(Command(row+12,muted?L("恢复声音","Unmute"):L("静音","Mute"),"M"))SetSessionMute(!muted);
        float Rail(int n,string text,float value,float min=0,float max=1){
            float top=y+row+80+43*n;
            var bounds=new Rect(x+186,top+4,234,30);
            bool hot=bounds.Contains(Event.current.mousePosition);
            var prev=GUI.color;GUI.color=Color.clear;
            float v=GUI.HorizontalSlider(bounds,value,min,max);GUI.color=prev;
            float width=228*Mathf.InverseLerp(min,max,v);
            TextAt(x,top,185,32,text,17,hot?Chalk:Marginal);
            Fill(x+190,top+16,228,2,Thread);Fill(x+190,top+16,width,2,hot?Brass:Chalk);
            Fill(x+188+width,top+10,4,14,hot?Chalk:Brass);
            TextAt(x+427,top,78,32,max==1?Mathf.RoundToInt(v*100)+"%":v.ToString("0.00"),16,Chalk,TextAnchor.MiddleRight);
            return v;
        }
        float light=Rail(0,L("普通区亮度","Hall brightness"),hallLevel);
        if(light!=hallLevel){hallLevel=light;RefreshHallLight();}
        hum=Rail(1,L("荧光灯嗡鸣","Lamp hum"),hum);
        gait=Rail(2,L("脚步与衣料","Steps and suit"),gait);
        voiceLevel=Rail(3,L("人声与幻听","Voices"),voiceLevel);
        sensitivity=Rail(4,L("鼠标灵敏度","Mouse speed"),sensitivity,.35f,3.6f);
        Fill(x,y+778,505,1,Thread);
        TextAt(x,y+796,626,26,L("WASD 移动      Shift 快跑      Ctrl 蹲下      空格 跳跃      E 交互 / 侧身","WASD Move    Shift Run    Ctrl Duck    Space Jump    E Use / Squeeze"),16,Marginal);
        TextAt(x,y+829,650,26,L("V 录像机      F 手电      B 挎包      Tab 理智      F1 帧率      F2 画质","V Tape    F Torch    B Bag    Tab SAN    F1 Stats    F2 Quality"),16,Marginal);
        TextAt(x,y+874,665,30,pairRun&&inDepot?L("双人探索中菜单不会暂停世界","Online play continues while the menu is open"):inDepot?L("R 换电池    G 收起杏仁水    录像时按住左 Alt 补光","R Battery    G Stow water    Tape + Left Alt: fill light"):L("V 查看干扰   /   迎着潮痕走，也可录像时按住 E","V: investigate. Walk into damp paper or record + hold E."),16,Brass);
        Fill(w-525,y+865,466,39,new Color(.015f,.015f,.012f,.50f));
        TextAt(w-571,y+861,490,44,PictureMode+(pairRun?L("    /    双人 · 不存档","    /    Co-op · No save"):practice?"":L("    /    进层时自动保存","    /    Entry autosave")),16,Chalk,TextAnchor.MiddleRight);
        if(resume)SetPause(false);else if(back)ReturnToRun();else if(tools){if(pairRun)PairEnd("已离开双人房间");else OpenConsole(false);}
        else if(exit){Save();Application.Quit();}
    }
    void FieldInventory(float w,float h){
        Wash(0,h-378,w,378,.98f,true);
        float x=w*.5f-450;
        PrintTitle(x,h-278,325,54,L("随身挎包","Field bag"),33);
        TextAt(x+315,h-263,585,34,L("容量   ","LOAD   ")+CountPack()+" / 8         "+L("手电电量   ","CELL   ")+Mathf.CeilToInt(shift.battery)+"%",17,Chalk,TextAnchor.MiddleRight);
        Fill(x,h-211,900,1,Thread);
        int hover=PackAt(BagPointer,w,h);
        for(int i=0;i<6;i++){
            var r=PackCell(i,w,h);
            bool active=i==selected;
            if(active||i==hover)Fill(r.x,r.y,r.width,r.height,new Color(.91f,.71f,.42f,hover==i?.084f:.045f));
            if(active)Fill(r.x,r.y-1,r.width,3,Brass);
            TextAt(r.x+12,r.y,40,r.height,"0"+(i+1),14,active?Brass:Marginal);
            TextAt(r.x+46,r.y,195,r.height,ItemName(i),19,active?Brass:shift.bag[i]>0?Chalk:Marginal);
            TextAt(r.xMax-48,r.y,36,r.height,"× "+shift.bag[i],17,active?Brass:Marginal,TextAnchor.MiddleRight);
        }
        string desc=selected==0?L("理智 +35   /   安定 20 秒","SAN +35   /   20s calm"):
            selected==1?L("更换手电电池","Refill flashlight"):
            selected==2?L("生命 +46   /   静止包扎 2 秒","Health +46   /   Stand still 2s"):
            selected==3?L("饱食 +45   /   开罐有声","Food +45   /   Noisy"):
            selected==4?L("粉笔剩余 ","Strokes left: ")+(shift.bag[4]*8-shift.chalkSpent):
            L("近照 90 秒   /   Level 1","90s glow   /   Level 1");
        TextAt(x,h-78,310,40,desc,17,Brass);
        TextAt(x+285,h-78,615,40,L("滚轮 / 1–6 选择    右键 旋转    左键 / E 使用    Q 放下    B 收起","Wheel / 1–6 select   RMB rotate   Click / E use   Q drop   B close"),16,Marginal,TextAnchor.MiddleRight);
    }
}


// Two trusted peers. The room creator arbitrates who got to Freight first.
// Before both occupy Freight, no pose, item or actor stream crosses the wire.
public sealed partial class HdrpWalk {
    bool pairRun,pairLeaving,seenPeer,peerTorch,gotWorld,awaitLoot,peerCrouch;
    int lootSeq,remoteSeq,lootOp,lootKind,remoteSpace;
    float poseClock,worldClock,peerYaw,peerPitch,peerPace,peerStride,echoAfter=7;
    Vector3 peerAt,peerGoal;
    Transform companion;
    Transform[] companionBones;
    Stalker companionPose;
    Light companionLamp;
    AudioSource companionBoots;
    int doorRowMask;
    bool PairFollower=>pairRun&&inDepot&&!LanPair.Owner;
    static void Vec(System.IO.BinaryWriter b,Vector3 p){b.Write(p.x);b.Write(p.y);b.Write(p.z);}
    static float Scalar(System.IO.BinaryReader b,float lo,float hi){
        float f=b.ReadSingle();if(!(f>=lo&&f<=hi))throw new System.IO.InvalidDataException();return f;
    }
    static Vector3 Place(System.IO.BinaryReader b)=>P(Scalar(b,-67,67),Scalar(b,-8,11),Scalar(b,-24,78));
    static void RequirePair(bool valid){if(!valid)throw new System.IO.InvalidDataException();}
    void PairBegin(){
        pairRun=LanPair.Active;
        if(!pairRun)return;
        Application.runInBackground=true;
        if(!inDepot)return;
        if(available==null||!available[0]||!available[1]||!available[2]){
            PairEnd("实体模型不完整，请完整解压同一版游戏");return;
        }
        LanPair.EnterDock();
    }
    void PairEnd(string why){
        if(pairLeaving)return;
        pairLeaving=leaving=true;LanPair.Leave();LanPair.Close(why);
        arriving=null;forceFresh=false;AudioListener.pause=false;AudioListener.volume=1;
        UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(ReelTitle.Leader,UnityEngine.SceneManagement.LoadSceneMode.Single);
    }
    // Render a short timeline of actual samples, rather than chasing the last
    // received transform each frame. Clock offset is estimated independently on
    // the two PCs. Extrapolation is bounded and never affects AI pathfinding.
    sealed class MotionLine {
        const int N=12;
        readonly Vector3[] at=new Vector3[N];
        readonly float[] time=new float[N],yaw=new float[N];
        int end,count;
        float offset,last;
        public bool HasData=>count>0;
        public void Clear(){count=0;end=0;}
        public void Push(float t,Vector3 p,float angle){
            if(count>0&&(t-time[end]>.65f||t<time[end]||(at[end]-p).sqrMagnitude>12.25f))Clear();
            if(count==0){offset=Time.unscaledTime-t;last=t;}
            else {
                offset=Mathf.Min(offset+.00035f,Time.unscaledTime-t);
                if(t==time[end]){at[end]=p;yaw[end]=angle;return;}
            }
            end=(end+1)%N;at[end]=p;time[end]=t;yaw[end]=angle;
            count=Mathf.Min(count+1,N);
        }
        public Vector3 Read(float lag,out float face,out float pace){
            face=yaw[end];pace=0;
            if(count<2)return at[end];
            float target=Time.unscaledTime-offset-lag;
            last=Mathf.Max(last,Mathf.Min(target,time[end]+.065f));
            int b=end,a=(end+N-1)%N;
            for(int i=2;i<count&&time[a]>last;i++){b=a;a=(a+N-1)%N;}
            float gap=Mathf.Max(.001f,time[b]-time[a]);
            float blend=Mathf.Clamp((last-time[a])/gap,0,1);
            face=Mathf.LerpAngle(yaw[a],yaw[b],blend);
            Vector3 velocity=Vector3.ClampMagnitude((at[b]-at[a])/gap,5.5f);
            if(target<time[end]+.095f)pace=velocity.magnitude;
            return Vector3.Lerp(at[a],at[b],blend)+velocity*Mathf.Clamp(last-time[b],0,.065f);
        }
    }
    readonly MotionLine playerLine=new MotionLine();
    float actorClock,refreshClock,poseIdle,lastPitch,lastYaw,statsClock;
    int pairEpoch,requestIndex,cachedBag=-1,cacheRoute,cacheOpen,cacheTaken,cacheStage,cacheBank;
    bool fullWorld,poseReady,lastCrouch,lastLamp,cacheOff,cacheBranch,cacheReverse;
    float cacheLift,cacheDoor;
    Vector3 requestAt,lastSent;
    string netLabel="";
    float lastActorAt,peerReceivedAt;
    readonly float[] frameCosts=new float[180],orderedCosts=new float[180];
    int costIndex,costCount;
    void ReadPerformance(float dt){
        frameCosts[costIndex]=Time.unscaledDeltaTime*1000;
        costIndex=(costIndex+1)%frameCosts.Length;
        costCount=Mathf.Min(costCount+1,frameCosts.Length);
        if((statsClock-=dt)>0)return;
        statsClock=.5f;Array.Copy(frameCosts,orderedCosts,costCount);Array.Sort(orderedCosts,0,costCount);
        float p95=orderedCosts[Mathf.Max(0,Mathf.CeilToInt(costCount*.95f)-1)];
        string state=!inDepot?"L0":LanPair.Owner?"SIM":lastActorAt>0?"AI "+Mathf.RoundToInt((Time.unscaledTime-lastActorAt)*1000)+"ms":"SYNC";
        netLabel=LanPair.Summary+"\nP95 "+p95.ToString("0.0")+" ms    "+state;
    }
    int floorSent=-1;
    readonly Vector3[] floorWas=new Vector3[24];
    readonly int[] kindWas=new int[24];
    bool FloorChanged(){
        if(shift.floor.Count!=floorSent)return true;
        for(int i=0;i<floorSent;i++)
            if(shift.floor[i].kind!=kindWas[i]||shift.floor[i].pos!=floorWas[i])return true;
        return false;
    }
    void SendPose(bool force){
        Vector3 pos=transform.position-Yard;
        bool lamp=wantsTorch&&!Drinking&&!bagOpen&&shift.battery>0,low=body.height<1.56f;
        float angle=transform.eulerAngles.y;
        int bag=shift.chalkSpent;
        foreach(int n in shift.bag)bag=(bag<<4)|n;
        bool load=force||!poseReady||bag!=cachedBag||poseRoute!=shift.route;
        if(!load&&poseIdle>0&&lastCrouch==low&&lamp==lastLamp&&(pos-lastSent).sqrMagnitude<.000016f&&
            Mathf.Abs(Mathf.DeltaAngle(angle,lastYaw))<.16f&&Mathf.Abs(pitch-lastPitch)<.16f)return;
        poseReady=true;lastCrouch=low;lastLamp=lamp;lastSent=pos;lastPitch=pitch;lastYaw=angle;poseIdle=.36f;
        if(load){
            // Inventory reports are reliable ordering barriers, not replaceable poses.
            var bagReport=LanPair.Begin(LanPair.Pack);
            bagReport.Write((byte)Mathf.Clamp(8-CountPack(),0,8));bagReport.Write((byte)shift.route);
            foreach(int n in shift.bag)bagReport.Write((byte)n);
            bagReport.Write((byte)shift.chalkSpent);LanPair.Commit();
            cachedBag=bag;poseRoute=shift.route;
        }
        var w=LanPair.Begin(LanPair.Pose);
        w.Write(Time.unscaledTime);Vec(w,pos);w.Write(angle);w.Write(pitch);w.Write(lamp);w.Write(low);LanPair.Commit();
    }
    int poseRoute;
    void RepeatRequest(){
        var w=LanPair.Begin(LanPair.Request);
        w.Write(lootSeq);w.Write((byte)lootOp);w.Write(requestIndex);w.Write(lootKind);Vec(w,requestAt);LanPair.Commit();
    }
    bool PairFrame(){
        if(!pairRun)return false;
        if(pairLeaving||leaving)return true;
        LanPair.Tick(this);
        if(!LanPair.Active){PairEnd(LanPair.Notice);return true;}
        if(LanPair.Recovering){
            if(Input.GetKeyDown(KeyCode.Escape))PairEnd("已离开双人房间");
            else if(Input.GetKeyDown(KeyCode.R))LanPair.RetryNow();
            return true; // No simulation, damage, item timers or level transition.
        }
        float dt=Mathf.Min(Time.unscaledDeltaTime,.12f);
        if(pairEpoch!=LanPair.Epoch){
            pairEpoch=LanPair.Epoch;gotPeerFrame=seenPeer=gotWorld=poseReady=false;awaitingActors=inDepot&&PairFollower&&LanPair.Linked;
            playerLine.Clear();peerPace=peerStride=0;actorClock=worldClock=poseClock=0;
            foreach(var a in beasts)if(a!=null)a.wire.Clear();
            if(companion)companion.gameObject.SetActive(false);
            Caption(L("连接已恢复，继续探索","Reconnected"),2.4f);
        }
        if(monitor)ReadPerformance(dt);
        if(inDepot&&LanPair.Linked){
            bool first=!gotPeerFrame;
            if(first){
                gotPeerFrame=true;fullWorld=sendTrail=true;
                poseClock=worldClock=actorClock=0;
                SendPose(true);
                if(PairFollower&&awaitLoot)RepeatRequest();
            }
            poseIdle-=dt;
            if((poseClock-=dt)<=0){poseClock=Mathf.Max(0,poseClock+1f/30);SendPose(false);}
            if(seenPeer)PairAvatar(dt);
            if(LanPair.Owner){
                refreshClock-=dt;
                if((worldClock-=dt)<=0||sendTrail){
                    worldClock=.1f;
                    if(refreshClock<=0||fullWorld){fullWorld=sendTrail=true;refreshClock=4;}
                    PairSendWorld();
                }
                if((actorClock-=dt)<=0){
                    actorClock=Mathf.Max(0,actorClock+.05f);SendActors(first);
                }
            }
        }
        if(!LanPair.Linked)gotPeerFrame=false;
        if(inDepot&&PairFollower&&(!gotWorld||awaitingActors))return true;
        if(inDepot&&!Dead&&!paused&&land<=0&&drop<=0)PairEcho(dt);
        return false;
    }
    bool liveActors,awaitingActors;
    void SendActors(bool force){
        int mask=0;
        for(int i=0;i<beasts.Length;i++)if(beasts[i].rig.root.gameObject.activeSelf)mask|=1<<i;
        if(mask==0&&!liveActors&&!force)return;
        liveActors=mask!=0;
        var w=LanPair.Begin(LanPair.Actors);w.Write(Time.unscaledTime);w.Write((ushort)mask);
        for(int i=0;i<beasts.Length;i++)if((mask&(1<<i))!=0){
            var a=beasts[i];Vec(w,a.here);w.Write(a.rig.root.localEulerAngles.y);
            w.Write((byte)a.mode);w.Write(a.chasingPeer);w.Write(a.fadeLeft>0);
            w.Write(a.strike);if(a.strike>0)Vec(w,a.aim);
        }
        LanPair.Commit();
    }
    void ReadActors(System.IO.BinaryReader b){
        RequirePair(PairFollower);
        float t=Scalar(b,0,100000000f);int mask=b.ReadUInt16();
        awaitingActors=false;lastActorAt=mask!=0?Time.unscaledTime:0;
        for(int i=0;i<beasts.Length;i++){
            var a=beasts[i];
            if((mask&(1<<i))==0){
                if(a.rig.root.gameObject.activeSelf){a.rig.root.gameObject.SetActive(false);a.throat.Stop();a.wire.Clear();}
                continue;
            }
            var target=Place(b);float angle=Scalar(b,-1,361);int mode=b.ReadByte();RequirePair(mode<=(int)Drive.Ambush);
            if(!a.rig.root.gameObject.activeSelf)ArriveActor(i,target);
            a.next=target;a.wire.Push(t,target,angle);a.mode=(Drive)mode;a.chasingPeer=b.ReadBoolean();a.fadeLeft=b.ReadBoolean()?.5f:0;
            float strike=Scalar(b,0,1.1f);
            if(strike>0){a.aim=Place(b);a.strike=strike;}
        }
    }
    void PairEcho(float dt){
        if(shift.calm>0||sanity.Points>50||Sheltered||bagOpen||muted||red.Blind||Pursued())return;
        if((echoAfter-=dt)>0)return;
        echoAfter=sanity.Points<=10?5: sanity.Points<=25?10:19;
        if(!echoFoot||!inDepot||soles==null||soles.Length==0)return;
        echoFoot.transform.position=transform.position-transform.forward*3.2f+transform.right*1.7f;
        echoFoot.pitch=.87f;echoFoot.PlayOneShot(soles[bootNoise.Next(6)],gait*.41f);
        if(sanity.Points<=25&&eventId<0&&subtitleTime<=0)StartIncident(8);
    }
    void PairAvatar(float dt){
        if(!companion){
            companion=NodeAt(depot,"Second explorer",peerGoal);
            var suit=kit.BorrowSuit(companion,out companionBones);
            companionPose=new Stalker{kind=2,rig=new Puppet{root=companion},mode=Drive.Patrol,
                doubleSkin=new DoubleSkin{bone=companionBones,interior=Array.Empty<PeelBand>()}};
            suit.updateWhenOffscreen=false;
            companionPose.display=new Renderer[]{suit};
            companionBoots=Channel("Companion / boots",17);
            var anchor=NodeAt(companion,"Second torch",P(.20f,1.37f,.29f));
            var hd=anchor.gameObject.AddHDLight(LightType.Spot);
            companionLamp=anchor.GetComponent<Light>();companionLamp.lightUnit=LightUnit.Candela;
            companionLamp.range=14;companionLamp.spotAngle=35;companionLamp.intensity=265;
            companionLamp.color=RGB(.94f,.964f,1);hd.EnableShadows(false);
            peerAt=peerGoal;
        }
        if(!companion.gameObject.activeSelf){companion.gameObject.SetActive(true);peerAt=peerGoal;}
        var prev=peerAt;
        peerAt=playerLine.Read(.058f+Mathf.Min(.064f,LanPair.Jitter*.0015f),out var heading,out var pace);
        float travel=Vector3.Distance(prev,peerAt);
        peerPace=Mathf.Lerp(peerPace,Mathf.Min(4.2f,pace),1-Mathf.Exp(-16*dt));
        companion.SetLocalPositionAndRotation(peerAt,Quaternion.Euler(0,heading,0));
        float step=AnimationStep(companionPose,dt,(peerAt-(transform.position-Yard)).sqrMagnitude);
        if(step>0){
            UpdateDisguise(companionPose,step,peerPace);
            if(peerCrouch){companion.localScale=P(1,.71f,1);companionBones[1].localRotation*=Quaternion.Euler(12,0,0);}
        }
        if(companionLamp.enabled!=peerTorch)companionLamp.enabled=peerTorch;
        if(peerTorch)companionLamp.transform.localRotation=Quaternion.Euler(peerPitch,0,0);
        companionBoots.transform.position=Yard+peerAt+Vector3.up*.18f;
        if(travel<1)peerStride+=travel;
        if(peerStride>(peerPace>2.85f?.95f:.77f)){
            peerStride=0;
            if(!muted)companionBoots.PlayOneShot(soles[(Flooded(peerAt)?6:0)+bootNoise.Next(6)],gait*.61f);
            if(LanPair.Owner)Announce(Yard+peerAt,peerCrouch?2.2f:peerPace>2.85f?13:6.8f);
        }
    }
    bool PeerTarget(Stalker a,Vector3 self){
        if(!LanPair.Owner||!seenPeer||Time.unscaledTime-peerReceivedAt>1.2f||Refuge(peerGoal))return false;
        float ds=(peerGoal-a.here).sqrMagnitude;
        return ds<23*23&&Sight(a.here,peerGoal)&&(Sheltered||!Sight(a.here,self)||ds<(self-a.here).sqrMagnitude);
    }
    bool InPeerBeam(Stalker a){
        if(!seenPeer||!LanPair.Owner||!peerTorch||a.kind!=0||Time.unscaledTime-peerReceivedAt>1.2f)return false;
        var d=a.here-peerGoal;
        return d.sqrMagnitude<14*14&&Vector3.Dot(Quaternion.Euler(peerPitch,peerYaw,0)*Vector3.forward,d.normalized)>.946f&&Sight(a.here,peerGoal);
    }
    void PairSendWorld(){
        bool floor=fullWorld||FloorChanged();
        int mask=0;
        for(int i=0;i<rowLights.Count&&i<31;i++)if(rowLights[i].enabled)mask|=1<<i;
        bool switches=fullWorld||mask!=sentRows||cacheOpen!=shift.openMask||cacheTaken!=shift.takenMask||
            cacheRoute!=shift.route||cacheStage!=shift.stage||cacheBank!=previousBank||cacheOff!=serviceOff||
            cacheBranch!=shift.branch||cacheReverse!=reverseTrip||cacheLift!=lift08||cacheDoor!=doorLift;
        if(!floor&&!switches&&!sendTrail&&shift.stage<2)return;
        var w=LanPair.Begin(LanPair.World);
        w.Write((byte)((switches?1:0)|(floor?2:0)));w.Write(shift.timer);
        if(switches){
            w.Write(cacheOpen=shift.openMask);w.Write(cacheTaken=shift.takenMask);w.Write(cacheRoute=shift.route);
            w.Write((byte)(cacheStage=shift.stage));w.Write(cacheBranch=shift.branch);w.Write(cacheOff=serviceOff);
            w.Write(cacheLift=lift08);w.Write(cacheDoor=doorLift);w.Write(cacheReverse=reverseTrip);
            cacheBank=previousBank;w.Write((byte)(previousBank<0?6:previousBank%10));w.Write(sentRows=mask);
        }
        if(floor){
            floorSent=shift.floor.Count;w.Write((byte)floorSent);
            for(int i=0;i<floorSent;i++){
                var f=shift.floor[i];w.Write((byte)(kindWas[i]=f.kind));Vec(w,floorWas[i]=f.pos);
            }
        }
        WriteTrail(w);LanPair.Commit();fullWorld=false;
    }
    int sentRows;
    readonly Transform[] rehome=new Transform[24];
    readonly int[] floorKinds=new int[24];
    readonly Vector3[] floorPoints=new Vector3[24];
    void ReadDrops(System.IO.BinaryReader b){
        int count=b.ReadByte();RequirePair(count<=24);
        for(int i=0;i<count;i++){
            int kind=b.ReadByte();RequirePair(kind<6);var pos=Place(b);RequirePair(InsideDock(pos));
            floorKinds[i]=kind;floorPoints[i]=pos;rehome[i]=null;
            for(int j=0;j<loose.Count&&j<shift.floor.Count;j++){
                var f=shift.floor[j];
                if(loose[j]&&f.kind==kind&&f.pos==pos){rehome[i]=loose[j];loose[j]=null;break;}
            }
        }
        foreach(var obj in loose)if(obj){obj.gameObject.SetActive(false);Destroy(obj.gameObject);}
        loose.Clear();
        while(shift.floor.Count>count)shift.floor.RemoveAt(shift.floor.Count-1);
        for(int i=0;i<count;i++){
            if(shift.floor.Count==i)shift.floor.Add(new Fallen());
            var f=shift.floor[i];f.kind=floorKinds[i];f.pos=floorPoints[i];
            loose.Add(rehome[i]?rehome[i]:FloorItem(f.kind,f.pos));rehome[i]=null;
        }
    }
    void PairWorld(System.IO.BinaryReader b){
        RequirePair(PairFollower);
        int flags=b.ReadByte();RequirePair(flags<=3&&(gotWorld||flags==3));
        shift.timer=Scalar(b,-1,500);
        if((flags&1)!=0){
            int open=b.ReadInt32(),taken=b.ReadInt32(),route=b.ReadInt32();
            int changed=gotWorld?shift.takenMask^taken:-1;
            shift.openMask=open;shift.takenMask=taken;shift.route|=route&31;
            if(changed!=0)for(int i=0;i<crates.Count;i++){
                var c=crates[i];
                for(int j=0;j<c.kinds.Length;j++){
                    int bit=1<<(3*i+j);
                    if((changed&bit)!=0)c.stacks[j].gameObject.SetActive((taken&bit)==0);
                }
            }
            int stage=b.ReadByte();RequirePair(stage<=3);
            shift.stage=stage;shift.branch=b.ReadBoolean();serviceOff=b.ReadBoolean();
            float lift=Scalar(b,0,3.3f),door=Scalar(b,0,3.3f);
            bool moved=!gotWorld||lift!=lift08||door!=doorLift;
            lift08=lift;doorLift=door;
            if(moved||gateStatus!=Has(Feed)){GatePose();gateStatus=Has(Feed);}
            reverseTrip=b.ReadBoolean();int bank=b.ReadByte();RequirePair(bank<=6);
            Distribute(bank,!gotWorld);int mask=b.ReadInt32();
            if(doorRowMask!=mask||!gotWorld){
                doorRowMask=mask;
                for(int i=0;i<rowLights.Count&&i<31;i++){
                    bool on=(mask&(1<<i))!=0;
                    rowLights[i].enabled=on;
                    foreach(var r in rowGlass)if(r&&Mathf.Abs(r.bounds.center.x-rowLights[i].transform.position.x)<3)r.enabled=on;
                }
            }
        }
        blackout=shift.stage>=2?Mathf.Max(.01f,shift.timer):0;
        if((flags&2)!=0)ReadDrops(b);
        ReadTrail(b);gotWorld=true;
    }
    bool gateStatus,gotPeerFrame,previousReceipt;
    void PairActor(Stalker a,float dt){
        if(!a.rig.root.gameObject.activeSelf)return;
        if(!a.wire.HasData)return;
        float lag=.078f+Mathf.Min(.07f,LanPair.Jitter*.0015f);
        a.here=a.wire.Read(lag,out float heading,out float measured);
        a.travelRate=Mathf.Lerp(a.travelRate,Mathf.Min(4.2f,measured),1-Mathf.Exp(-19*dt));
        float velocity=a.travelRate;
        var view=a.rig.root;
        view.SetLocalPositionAndRotation(a.here,Quaternion.Euler(0,heading,0));
        a.throat.transform.position=view.position+Vector3.up*(a.kind==1?.7f:1.55f);
        a.contact-=dt;a.step-=dt;a.beat-=dt;
        if(a.kind==0)SmileLight(a,a.fadeLeft>0?.21f:1);
        else{
            if(a.kind==1)RangeTick(a,(view.position-transform.position).sqrMagnitude);
            if(a.kind==2){UpdateDisguise(a,dt,velocity);Lure(a,(view.position-transform.position).magnitude);}
            var rel=transform.position-Yard-a.here;
            float poseStep=AnimationStep(a,dt,rel.sqrMagnitude);
            if(poseStep>0)StridePose(a,poseStep,velocity,rel);
            if(a.step<=0&&velocity>.35f&&a.mode!=Drive.Stalk){
                a.step=Mathf.Clamp(1.02f/velocity,.22f,.73f);
                if(!muted)a.throat.PlayOneShot(soles[bootNoise.Next(6)],gait*.49f);
            }
            if(a.beat<=0&&a.mode==Drive.Chase){Growl(a);a.beat=4.3f;}
        }
        if(Time.unscaledTime-lastActorAt<.4f&&(a.next-(transform.position-Yard)).sqrMagnitude<9)
            ResolveContact(a);
    }
    // type 0: open; 1: take slot; 2: take floor entry; 3: drop;
    // 4: panel; 5: latch. Only one client transaction can be outstanding.
    bool PairRequest(int op,int item,int kind,Vector3 at){
        if(!PairFollower)return false;
        if(awaitLoot||!gotWorld)return true;
        if((op==1||op==2)&&CountPack()>=8){Toast(L("挎包已满","Bag full"));return true;}
        ++lootSeq;awaitLoot=true;lootOp=op;lootKind=kind;requestAt=at;requestIndex=item;
        SendPose(true);RepeatRequest();return true;
    }
    bool PairResolve(int op,int item,int kind,Vector3 pt){
        if(!seenPeer||!InsideDock(peerGoal)||kind<0||kind>=6)return false;
        if(op==6||op==7)return PeerTrail(op,item,kind,pt);
        bool Near(Vector3 p)=>Vector3.Distance(p,peerGoal+Vector3.up*1.35f)<=3.15f;
        if(op==0||op==1){
            if(item<0||item>=3*crates.Count)return false;
            int slot=item/3,j=item%3;var c=crates[slot];
            if(!Near(c.aim-Yard))return false;
            if(op==0){shift.openMask|=1<<slot;HandEvent(0,c.aim);return true;}
            if(remoteSpace<1||j>=c.kinds.Length||c.kinds[j]!=kind||(shift.openMask&(1<<slot))==0||(shift.takenMask&(1<<item))!=0)return false;
            shift.takenMask|=1<<item;c.stacks[j].gameObject.SetActive(false);HandEvent(1,c.aim);return true;
        }
        if(op==2){
            if(remoteSpace<1||!Near(pt))return false;
            int i=shift.floor.FindIndex(f=>f.kind==kind&&(pt-f.pos).sqrMagnitude<.00001f);
            if(i<0)return false;
            shift.floor.RemoveAt(i);Destroy(loose[i].gameObject);loose.RemoveAt(i);HandEvent(1,Yard+pt);return true;
        }
        if(op==3){
            if(peerBag[kind]<=(kind==4&&peerWear>0?1:0)||OnPuddle(Yard+pt))return false;
            if(!Physics.Raycast(Yard+pt+Vector3.up*.18f,Vector3.down,out var ground,.23f,~0,QueryTriggerInteraction.Ignore)||
                ground.normal.y<.93f||Mathf.Abs((ground.point-Yard).y-pt.y+.009f)>.025f)return false;
            if(!Near(pt)||!InsideDock(pt)||shift.floor.Count>=24||shift.floor.Exists(f=>(f.pos-pt).sqrMagnitude<.0196f))return false;
            shift.floor.Add(new Fallen{kind=kind,pos=pt});loose.Add(FloorItem(kind,pt));return true;
        }
        if(op==4){
            if(!panels.Exists(x=>Near(x-Yard)))return false;
            if(Has(CampNote|LogTape)&&!Has(Feed)){shift.route|=Feed;shift.branch=blackout>0;serviceOff=false;GatePose();}
            else if(blackout>0){shift.branch=true;serviceOff=false;}else ServicePower(!serviceOff);
            Distribute(blackout>0?0:6,true);return true;
        }
        if(op==5&&Has(Feed)&&Near(latch08)){shift.route|=Unlatched;return true;}
        return false;
    }
    internal void PairReceive(byte kind,System.IO.BinaryReader b){
        if(kind==LanPair.Pose){
            float stamp=Scalar(b,0,100000000f);peerGoal=Place(b);peerYaw=Scalar(b,-1,361);peerPitch=Scalar(b,-100,100);
            peerTorch=b.ReadBoolean();peerCrouch=b.ReadBoolean();
            playerLine.Push(stamp,peerGoal,peerYaw);seenPeer=true;peerReceivedAt=Time.unscaledTime;
        }else if(kind==LanPair.Actors)ReadActors(b);
        else if(kind==LanPair.Pack){
            remoteSpace=b.ReadByte();RequirePair(remoteSpace<=8);
            int report=b.ReadByte();int total=0;
            for(int k=0;k<peerBag.Length;k++){peerBag[k]=b.ReadByte();total+=peerBag[k];}
            peerWear=b.ReadByte();RequirePair(total+remoteSpace==8&&peerWear<8&&(peerWear==0||peerBag[4]>0));
            if(LanPair.Owner)shift.route|=report&(CampNote|LogTape|GateCleared);
        }else if(kind==LanPair.Tin){
            var pt=Place(b);
            if(seenPeer&&(peerGoal-pt).sqrMagnitude<9)CanOpen(Yard+pt);
        }else if(kind==LanPair.World)PairWorld(b);
        else if(kind==LanPair.Request){
            RequirePair(LanPair.Owner);
            int id=b.ReadInt32();int op=b.ReadByte();int index=b.ReadInt32();int what=b.ReadInt32();var spot=Place(b);
            RequirePair(id>0&&(id==remoteSeq+1||id==remoteSeq));
            if(id!=remoteSeq){remoteSeq=id;previousReceipt=PairResolve(op,index,what,spot);}
            bool ok=previousReceipt;
            var w=LanPair.Begin(LanPair.Receipt);w.Write(id);w.Write(ok);LanPair.Commit();worldClock=0;
        }else{
            int answer=b.ReadInt32();bool accepted=b.ReadBoolean();
            RequirePair(answer>0&&answer<=lootSeq);
            if(!awaitLoot||answer!=lootSeq)return;
            awaitLoot=false;
            if(!accepted){Toast(L("物资或设备状态已改变","State changed"));return;}
            if(lootOp==6){ToolSpent(lootKind);if(toolGhost)toolGhost.gameObject.SetActive(false);}
            if(lootOp==1||lootOp==2)PackOne(lootKind,transform.position);
            if(lootOp==3){shift.bag[lootKind]--;if(bagOpen)BagView(false);Toast(L("物品已放下","Dropped"));}
        }
    }
}

public sealed partial class HdrpWalk {
    // One compact, unlit-by-bake set under the old scene, never a second map.
    // Only the camera moves. The ticket and the player's recoverable pose stay in the hall.
    Transform passage;
    Light passingLight;
    float headStart;
    void BuildPassage(){
        passage=NodeAt(art,"Last strip of carpet",P(0,0,98));
        var wall=Finish("Nicotine / borrowed passage",RGB(.52f,.36f,.18f),.19f);
        var screed=Finish("Dust / unfinished slab",RGB(.19f,.21f,.22f),.31f);
        Slab(passage,underlay,0,-.052f,.22f,3.64f,.1f,3.44f);
        Slab(passage,screed,0,-.052f,7.44f,3.64f,.1f,11);
        Slab(passage,graphite,0,2.93f,5.6f,3.68f,.15f,15);
        Slab(passage,voidMat,0,1.44f,12.86f,3.7f,3,.15f);
        for(int i=0;i<5;i++){
            float z=1.12f+i*2.6f;
            for(int k=-1;k<=1;k+=2){
                Slab(passage,i<2?wall:screed,k*1.84f,1.42f,z,.12f,2.86f,2.61f);
                Slab(passage,graphite,k*1.76f,.061f,z,.07f,.127f,2.61f);
                Slab(passage,i<2?underlay:gunmetal,k*1.76f,1.45f,z+1.24f,.11f,2.9f,.118f);
                if(i>=1){
                    Slab(passage,patina,k*1.761f,.53f,z,.06f,.61f,2.56f);
                    Slab(passage,honey,k*1.724f,.91f,z,.027f,.05f,2.6f);
                }
            }
            if(i>0)Slab(passage,honey,0,.003f,z,.089f,.005f,1.03f);
            Slab(passage,gunmetal,0,2.79f,z,1.31f,.106f,.3f);
            if(i!=2)Slab(passage,i==0?amberLamp:tube,0,2.72f,z,1.17f,.025f,.13f);
        }
        for(int k=0;k<2;k++)Part(passage,stockPipe,lineMat,P(-1.18f+k*.31f,2.55f,5.82f),P(.87f,6.8f,.87f),0,90);
        Batch(passage);
        passingLight=Lamp(passage,P(0,2.5f,1.27f),105,6,false,RGB(1,.76f,.43f));
        Lamp(passage,P(0,2.45f,7.86f),124,8,false,RGB(.57f,.75f,1));
        headStart=eye.transform.localPosition.y;
    }
    void FoldShot(float dt){
        float prev=drop;drop+=dt;
        if(drop<.31f)return;
        if(!passage){GatePower(false);BuildPassage();HDCamera.GetOrCreate(eye).Reset();}
        float t=Mathf.Clamp01((drop-.31f)/2.04f);
        float beat=t*Mathf.PI*8;
        var at=passage.position+P(.031f*Mathf.Sin(beat*.5f),Mathf.Clamp(headStart,1.48f,1.67f)-.041f*Mathf.Sin(beat),.32f+4.37f*t);
        eye.transform.SetPositionAndRotation(at,Quaternion.Euler(12*(1-Ease01(t/.58f))+1.15f*Mathf.Sin(beat),1.45f*Mathf.Sin(beat*.5f),1.6f*Mathf.Cos(beat*.5f)));
        eye.fieldOfView=focal+4*Ease01(t);
        passingLight.intensity=105*(1-Ease01(t/.64f));
        bed.volume*=Mathf.Exp(-dt*3);local.volume*=Mathf.Exp(-dt*3);
        if(!muted){
            if(Mathf.FloorToInt((prev-.31f)/.51f)!=Mathf.FloorToInt((drop-.31f)/.51f))
                foot.PlayOneShot(t<.46f?Sole(false):Sole(true),gait*.71f);
            if(prev<1.23f&&drop>=1.23f)foot.PlayOneShot(railKnock,.24f*hum);
        }
        if(drop>=2.45f)Send(Journey.Cross,true,nearCut);
    }
    float FoldShade(){
        if(drop<.32f)return Ease01(drop/.26f);
        return Mathf.Max(1-Ease01((drop-.35f)/.29f),Ease01((drop-1.99f)/.35f));
    }
    // One additional set of scuffs per repeat; an extra fixture materialises
    // behind the bend only once the player has crossed into the other copy.
    Transform[] repeats;
    Light returnStain;
    int shownPass=-1;
    void BuildRepetition(){
        repeats=new Transform[3];
        for(int i=0;i<3;i++){
            var root=repeats[i]=NodeAt(homeArt,"Repeat "+(i+1),Vector3.zero);
            Scores(root,P(-6.63f+i*.44f,1.28f,16.825f),.43f,211+i);
            var mark=Film("Footfall / repeat",1,2977);
            mark.SetFloat("_Amount",.75f);mark.SetFloat("_Seed",i*7.2f);mark.SetFloat("_Seconds",.12f);
            for(int j=0;j<4;j++){
                var print=FilmPlane(root,mark,P(-6.35f+j*.55f,.006f,18.54f-i*.44f+(j%2)*.14f),P(.17f,.37f,1),"Offset print");
                print.localRotation=Quaternion.Euler(90,83+i*7,0);
            }
            if(i<2){
                Slab(root,graphite,4.25f,2.61f,-18.26f+i*.54f,1.39f,.073f,.29f);
                Slab(root,i==0?tube:amberLamp,4.25f,2.561f,-18.26f+i*.54f,1.23f,.028f,.14f);
            }
            root.gameObject.SetActive(false);
        }
        returnStain=Lamp(art,P(8.4f,1.43f,20.9f),0,4.55f,false,RGB(1,.049f,.017f));
        returnStain.enabled=false;
    }
    void EchoPass(){
        if(repeats==null)return;
        int pass=stream.Inside||inDepot?0:path.InSpur?3:path.Passes;
        if(shownPass!=pass){
            for(int i=0;i<3;i++)repeats[i].gameObject.SetActive(i<pass);
            if(shownPass>=0&&pass>shownPass&&!muted){
                foot.PlayOneShot(railKnock,(pass==1?.12f:.23f)*hum);
                if(pass==2&&echoFoot){
                    echoFoot.transform.position=transform.position-transform.forward*2;
                    echoFoot.PlayOneShot(Sole(false),.34f*gait);
                }
            }
            shownPass=pass;
        }
        bool warn=pass==3&&!red.Inside;
        returnStain.enabled=warn;
        if(warn){
            returnStain.transform.position=P(8.4f,1.43f,20.9f);
            returnStain.intensity=19+3*Mathf.Sin(phaseTime*1.53f);
        }
    }
    // A sealed, unbaked pocket in the same Level 0 scene. The original baked
    // entrance is left intact for the gallery. World axes and threshold offsets
    // match on both sides; the other map and the stock warehouse are not loaded.
    static readonly Vector3 RedBase=P(0,0,158);
    Transform redSet,redColumn,redBayDoor,redScars,redTracks,redFootprints,redRift;
    readonly List<Light> redLights=new List<Light>();
    readonly List<Transform> redTubes=new List<Transform>();
    readonly List<float> redWatts=new List<float>();
    readonly Vector3[] redTrail=new Vector3[18];
    readonly Transform[] redPrints=new Transform[18];
    RedPassage redWalk;
    Light redExit;
    AudioSource redDrag,redBoot;
    AudioClip redScrape;
    float redPrevZ,redBlink,redStepAt,redNextStep,redNextDrag,redBuzz,redReply;
    int redStep,redPrint,redPathIndex;
    bool redLate,redLast,redMissing,redExitDead;
    Vector3 redStepPlace;
    void BuildCrimson(){
        redSet=NodeAt(art,"Negative / four rooms",RedBase);
        var shell=NodeAt(redSet,"Fixed envelope 14.4 x 16.8",Vector3.zero);
        var materials=Resources.FindObjectsOfTypeAll<Material>();
        var redPaper=seal.GetComponent<Renderer>().sharedMaterial;
        Material Stocked(string label,Material fallback){
            foreach(var m in materials)if(m&&m.name==label)return m;
            return fallback;
        }
        var pile=Stocked("Ochre pile",underlay);
        var roof=Stocked("Mineral panels",tear);
        var border=Stocked("Rubber skirting",graphite);
        var trim=Stocked("Grid tee",gunmetal);
        var paperCache=new Dictionary<(Material,int,int,int),Material>();
        Material Roll(Material source,int tone,float width,float height){
            var k=(source,tone,Mathf.RoundToInt(width*10),Mathf.RoundToInt(height*10));
            if(paperCache.TryGetValue(k,out var v))return v;
            v=Keep(new Material(source));v.name="Room / "+source.name+" "+tone;
            Color dye=tone==0?RGB(.76f,.164f,.147f):tone==1?RGB(.47f,.092f,.074f):
                tone==2?RGB(.281f,.063f,.049f):tone==3?RGB(.56f,.33f,.255f):RGB(.69f,.55f,.51f);
            v.SetColor("_BaseColor",dye);
            v.SetTextureScale("_BaseColorMap",new Vector2(width/2.4f,height/2.82f));
            paperCache.Add(k,v);return v;
        }
        // Metre-space endpoints. The foyer and return passage retain the
        // 2.82 m grid. The eastern hall rises one module above that line.
        Slab(shell,Roll(pile,3,14.4f,16.8f),2.4f,-.1f,8.4f,14.4f,.2f,16.8f,true);
        void Lid(float x,float z,float w,float d,float y){
            Slab(shell,Roll(roof,4,w,d),x,y+.075f,z,w,.15f,d,true);
            for(int i=1;i<Mathf.RoundToInt(w/.6f);i++)
                Slab(shell,trim,x-w*.5f+.6f*i,y-.005f,z,.016f,.014f,d);
            for(int i=1;i<Mathf.RoundToInt(d/.6f);i++)
                Slab(shell,trim,x,y-.006f,z-d*.5f+.6f*i,w,.015f,.016f);
        }
        Lid(-2.4f,5.7f,4.8f,11.4f,2.82f);
        Lid(4.8f,2.1f,9.6f,4.2f,2.82f);
        Lid(4.8f,7.8f,9.6f,7.2f,3.42f);
        Lid(2.4f,14.1f,14.4f,5.4f,2.82f);
        foreach(float z in new[]{4.2f,11.4f})Slab(shell,Roll(redPaper,1,9.6f,.6f),4.8f,3.12f,z,9.6f,.61f,.12f,true);
        Slab(shell,Roll(redPaper,1,7.2f,.6f),0,3.12f,7.8f,.14f,.61f,7.2f,true);
        void Wall(Transform r,float x,float z,float w,float d,int tone){
            Slab(r,Roll(redPaper,tone,Mathf.Max(w,d),3.42f),x,1.71f,z,w,3.42f,d,true);
            Slab(r,border,x,.058f,z,w+.027f,.116f,d+.027f);
            Slab(r,graphite,x,.119f,z,w+.022f,.011f,d+.022f);
        }
        // Offset the end wall by the depth of the original doorway return.
        Wall(shell,2.4f,-.12f,14.88f,.24f,0);
        Wall(shell,2.4f,16.92f,14.88f,.24f,2);
        foreach(float x in new[]{-4.92f,9.72f}){
            Wall(shell,x,5.7f,.24f,11.4f,x<0?1:0);
            Wall(shell,x,14.1f,.24f,5.4f,2);
        }
        // First turn, empty hall, U-shaped west passage, deep gallery.
        Wall(shell,5.70f,2.1f,.6f,4.2f,0);
        Wall(shell,8.35f,4.8f,2.50f,.54f,0);
        Wall(shell,2.1f,3.0f,4.2f,.24f,0);
        Wall(shell,0,2.55f,.24f,5.1f,1);
        Wall(shell,0,9.45f,.24f,3.9f,1);
        Wall(shell,-2.4f,7.05f,.24f,9.3f,1);
        Wall(shell,2.85f,11.4f,5.7f,.24f,1);
        Wall(shell,8.85f,11.4f,1.5f,.24f,1);
        Wall(shell,-1.14f,12.65f,.24f,2.5f,2);
        Wall(shell,1.86f,15.42f,.24f,2.76f,2);
        Wall(shell,4.62f,13.02f,.24f,3.24f,2);
        Wall(shell,8.25f,13.44f,2.7f,.24f,2);
        redColumn=NodeAt(redSet,"The one column",Vector3.zero);
        Wall(redColumn,3.9f,7.8f,1.2f,1.2f,0);
        redBayDoor=NodeAt(redSet,"A panel goes missing",Vector3.zero);
        Wall(redBayDoor,6.9f,11.4f,2.4f,.24f,1);
        // Only the diffuse strips go out. Sockets remain black in their recess.
        void Fitting(float x,float z,float y,float watts,bool corner=false){
            Slab(shell,graphite,x,y-.041f,z,1.33f,.072f,.49f);
            Slab(shell,gunmetal,x,y-.078f,z,1.256f,.016f,.42f);
            var face=NodeAt(redSet,"Twin strips",P(x,y-.104f,z));
            for(int side=-1;side<=1;side+=2){
                Slab(shell,tar,x+side*.60f,y-.107f,z,.07f,.066f,.33f);
                Slab(face,watts>0?tube:graphite,0,0,side*.091f,1.15f,.027f,.043f);
            }
            if(watts<=0)return;
            redTubes.Add(face);redWatts.Add(watts);
            redLights.Add(Lamp(redSet,P(x,y-.21f,z),watts,corner?4.1f:5.8f,false,corner?RGB(1,.57f,.42f):RGB(1,.735f,.61f)));
        }
        Fitting(8.08f,1.8f,2.82f,59);
        Fitting(2.4f,1.6f,2.82f,0);
        Fitting(6.61f,7.18f,3.42f,85,true);
        Fitting(1.81f,9.02f,3.42f,47);
        Fitting(4.2f,5.4f,3.42f,0);
        Fitting(-1.2f,3.6f,2.82f,27);
        Fitting(-3.6f,3.6f,2.82f,26);
        Fitting(-3.6f,8.4f,2.82f,26);
        Fitting(-3.6f,13.2f,2.82f,15);
        Fitting(.18f,15.65f,2.82f,0);
        Fitting(3.2f,12.74f,2.82f,13);
        Fitting(6.6f,15.63f,2.82f,0);
        // A warm rectangle of borrowed light, never an interactive destination.
        redRift=NodeAt(redSet,"Light under an impossible door",P(7.6f,0,16.778f));
        Slab(redRift,amberLamp,0,.156f,0,1.72f,.027f,.012f);
        Slab(redRift,amberLamp,-.86f,1.08f,0,.019f,1.87f,.012f);
        redExit=Lamp(redSet,P(7.55f,.62f,16.41f),25,3.3f,false,RGB(1,.77f,.28f));
        Batch(shell);
        var water=Keep(new Material(Resources.Load<Shader>("DockWater")){name="Capillary stain",renderQueue=2974});
        water.SetFloat("_Mode",4);water.SetFloat("_Seed",14.4f);
        foreach(var pt in crimsonDamp){
            var stain=FilmPlane(redSet,water,pt,P(3.3f,2.7f,1),"Sodden fibres");
            stain.localRotation=Quaternion.Euler(90,pt.x*18,0);
        }
        // Peeling seams and displaced registration change after the first fold.
        redScars=NodeAt(redSet,"Opened seams",Vector3.zero);
        for(int i=0;i<13;i++){
            bool west=i<6;
            var at=west?P(-4.786f,.81f+.24f*(i%3),2.35f+2.2f*i):P(-4.1f+1.79f*(i-6),.92f+.33f*(i%3),16.786f);
            var parent=NodeAt(i%3==0?redScars:redSet,"Split paper",at);
            if(west)parent.localRotation=Quaternion.Euler(0,90,0);
            Scores(parent,Vector3.zero,.49f+.21f*(i%4),2400+i);
            var ink=Film("Mildew",1,2976);
            ink.SetFloat("_Amount",.57f);ink.SetFloat("_Seconds",.19f);ink.SetFloat("_Seed",8+i);
            FilmPlane(parent,ink,P(.025f,-.45f,-.002f),P(1.22f,1.54f,1),"Mould");
            Slab(parent,underlay,.103f,.18f,-.021f,.082f,.37f,.005f).localRotation=Quaternion.Euler(-9,4,11);
        }
        redTracks=NodeAt(redSet,"A second trail",Vector3.zero);
        redFootprints=NodeAt(redSet,"My return path",Vector3.zero);
        var soleInk=Film("Heel / wet",1,2983);
        soleInk.SetFloat("_Amount",.59f);soleInk.SetFloat("_Seed",42);soleInk.SetFloat("_Seconds",.07f);
        Transform Boot(Transform r,Vector3 pos,float yaw){
            var stamp=NodeAt(r,"Half print",pos);
            stamp.localRotation=Quaternion.Euler(0,yaw,0);
            FilmPlane(stamp,soleInk,P(0,0,.052f),P(.119f,.163f,1),"Toe").localRotation=Quaternion.Euler(90,0,0);
            FilmPlane(stamp,soleInk,P(0,0,-.088f),P(.089f,.10f,1),"Heel").localRotation=Quaternion.Euler(90,0,0);
            return stamp;
        }
        for(int i=0;i<13;i++)Boot(redTracks,P(-3.39f+.15f*(i%2),.008f,3.31f+i*.59f),180+(i%2==0?-7:7));
        for(int i=0;i<redPrints.Length;i++)redPrints[i]=Boot(redFootprints,Vector3.zero,0);
        redDrag=Channel("Behind plaster",16);redBoot=Channel("Off-beat soles",12);
        distantVoice=Channel("Across the hall",20);nearVoice=Channel("At the shoulder",8);
        redScrape=ScrapeSound();
    }
    static readonly Vector3[] crimsonDamp={P(8,.004f,1.54f),P(1.15f,.004f,6.4f),P(-3.57f,.004f,8.7f),P(.45f,.004f,15.7f),P(6.5f,.004f,14.9f)};
    bool RedWet(Vector3 world){
        var at=world-RedBase;at.y=0;
        foreach(var patch in crimsonDamp)if((at-patch).sqrMagnitude<1.79f)return true;
        return false;
    }
    void PlaceInRed(Vector3 delta){
        body.enabled=false;transform.position+=delta;body.enabled=true;
        Physics.SyncTransforms();RebaseView(delta);HDCamera.GetOrCreate(eye).Reset();
        scanTimer=nearMix=pan=0;
    }
    void EnterCrimson(){
        if(!redSet)BuildCrimson();
        redSet.gameObject.SetActive(true);
        redWalk=default;redBlink=.17f;redLate=redLast=redMissing=redExitDead=false;
        redStep=redPrint=redPathIndex=0;redNextStep=0;redStepAt=0;
        red.SetDread(sanity.Points,bootNoise.Next(6));
        redNextDrag=11+red.Ending*1.73f;redReply=19+red.Ending;redBuzz=0;
        redColumn.gameObject.SetActive(true);redBayDoor.gameObject.SetActive(true);
        redTracks.gameObject.SetActive(false);redScars.gameObject.SetActive(false);
        foreach(var b in redPrints)b.gameObject.SetActive(false);
        if(returnStain)returnStain.enabled=false;
        PlaceInRed(RedBase-P(0,0,21));
        redPrevZ=transform.position.z-RedBase.z;
        for(int i=0;i<redTrail.Length;i++)redTrail[i]=transform.position;
        for(int i=0;i<2;i++)CrimsonPrint(transform.position-transform.forward*(.29f+.34f*i));
        CrimsonMute(muted);
        RedHallucinations(nearVoice,1.4f,.96f);
        RedHallucinations(distantVoice,24.1f,.84f);
        redDrag.transform.position=RedBase+P(8.38f,1.23f,.13f);
        if(!muted){redDrag.pitch=.71f;redDrag.PlayOneShot(railKnock,.25f*hum);}
    }
    void LeaveCrimson(){
        if(!redSet)return;
        nearVoice.Stop();distantVoice.Stop();redDrag.Stop();redBoot.Stop();
        redSet.gameObject.SetActive(false);
        redBlink=0;redWalk=default;redNextStep=0;
        if(returnStain)returnStain.enabled=false;
    }
    void CrimsonFold(Vector3 here,float t){
        float dz=redWalk.Advance(here.x,redPrevZ,here.z,t);
        if(dz!=0){
            // A matching pair of ceiling grids and uninterrupted carpet mask the fold.
            PlaceInRed(P(0,0,dz));redBlink=.105f;
            redScars.gameObject.SetActive(true);redTracks.gameObject.SetActive(true);
            redNextDrag=t+1.4f;
            if(!muted){
                redBoot.transform.position=transform.position-transform.forward*2;
                redBoot.pitch=.76f;redBoot.PlayOneShot(Sole(true),.42f*gait);
            }
        }
        redPrevZ=here.z+dz;
        red.Discover(redWalk.Turns>0,redWalk.Deep);
        if(redWalk.Shortcut&&redBayDoor.gameObject.activeSelf)redBayDoor.gameObject.SetActive(false);
        if(!redLate&&(redWalk.Turns>0||t>27+red.Ending*2)){
            redLate=true;redScars.gameObject.SetActive(true);redTracks.gameObject.SetActive(true);
        }
        if(redLate&&!redMissing){
            Vector3 to=RedBase+P(3.9f,1.6f,7.8f)-eye.transform.position;
            if(to.sqrMagnitude>6.25f&&Vector3.Dot(to.normalized,eye.transform.forward)<-.25f){
                redMissing=true;redColumn.gameObject.SetActive(false);
            }
        }
    }
    void FalseLight(float t){
        if(redWalk.Exposed&&!redExitDead){
            redExitDead=true;redBlink=.09f;
            redDrag.Stop();redNextDrag=t+3;
            if(!muted){redDrag.transform.position=RedBase+P(7.5f,1.5f,16.6f);
                redDrag.pitch=.48f;redDrag.PlayOneShot(railKnock,.23f*hum);}
        }
        float s=redExitDead?0:1-Ease01((t-red.OutAt+3)/4);
        redRift.gameObject.SetActive(s>.18f);
        redExit.enabled=s>0;redExit.intensity=31*s;
    }
    void RedPulse(float prev){
        float t=red.Seconds;
        redBlink=Mathf.Max(0,redBlink-(t-prev));
        if(!red.Blind)CrimsonFold(transform.position-RedBase,t);
        FalseLight(t);
        for(int i=0;i<redLights.Count;i++){
            float drop=1-Ease01((t-red.OutAt+5-(i%3)*2)/9);
            if(redLate&&i==0||redWalk.Turns>0&&i==5||redWalk.Turns>1&&i==4)drop=0;
            float flicker=.5f+.5f*Mathf.Sin(t*1.97f+i*13+Mathf.Sin(.71f*t));
            float dim=1-Ease01((t-10)/28)*(.29f+.38f*flicker);
            var l=redLights[i];l.intensity=redWatts[i]*dim*drop;
            bool live=!red.Blind&&l.intensity>.65f;
            l.enabled=live;
            if(redTubes[i].gameObject.activeSelf!=live)redTubes[i].gameObject.SetActive(live);
        }
        CrimsonSound(prev,t);
    }
    void CrimsonPrint(Vector3 world){
        int side=(redPrint&1)==0?1:-1;
        var mark=redPrints[(redPrint++)%redPrints.Length];
        var at=world+transform.right*(side*.095f);at.y=RedBase.y+.006f;
        mark.SetPositionAndRotation(at,Quaternion.Euler(0,transform.eulerAngles.y+side*7,0));
        mark.gameObject.SetActive(true);
    }
    void CrimsonStep(){
        var p=transform.position;
        redTrail[redPathIndex]=p;redPathIndex=(redPathIndex+1)%redTrail.Length;
        if(redStep<5||RedWet(p))CrimsonPrint(p);
        redStep++;
        var t=red.Seconds;
        if(t<14||redNextStep>0||redStep%3!=0)return;
        redNextStep=t+.31f+.14f*red.Ending;
        redStepPlace=redTrail[(redPathIndex+redTrail.Length-4)%redTrail.Length]+Vector3.up*.12f;
        redStepAt=t;
    }
    AudioClip ScrapeSound(){
        // Band-limited irregular grit dragged across a rough floor.
        const int rate=24000;
        var data=new float[rate*3];var dice=new System.Random(511);
        float bass=0,grit=0;
        for(int i=0;i<data.Length;i++){
            float t=(float)i/rate;float noise=(float)dice.NextDouble()*2-1;
            bass=Mathf.Lerp(bass,noise,.038f);grit=Mathf.Lerp(grit,noise,.205f);
            float force=.46f+.25f*Mathf.Sin(5*t+Mathf.Sin(7.6f*t))+.15f*Mathf.Sin(13*t);
            float edge=Ease01(t/.29f)*(1-Ease01((t-2.2f)/.8f));
            data[i]=edge*force*(bass*1.5f+.42f*(grit-bass)+.055f*Mathf.Sin(428*t+Mathf.Sin(52*t)));
        }
        var clip=Keep(AudioClip.Create("Dragging / room tone",data.Length,1,rate,false));
        clip.SetData(data,0);return clip;
    }
    void CrimsonMute(bool value){
        if(!redSet)return;
        redDrag.mute=redBoot.mute=nearVoice.mute=distantVoice.mute=value;
    }
    void CrimsonSound(float prev,float t){
        if(red.Blind){
            if(prev<red.BlackAt){redDrag.Stop();redBoot.Stop();}
            // The picture goes first. One last sound breaks the silence.
            if(!redLast&&t>=red.EndAt-3.25f&&!red.Dead){
                redLast=true;
                if(!muted){
                    redBoot.transform.position=eye.transform.position-transform.forward*.49f;
                    redBoot.pitch=red.Ending==0?.77f:red.Ending==1?.62f:.88f;
                    redBoot.PlayOneShot(red.Ending==0?Sole(true):red.Ending==1?railKnock:redScrape,
                        red.Ending==0?gait*.51f:hum*.43f);
                }
            }
            return;
        }
        float close=Ease01((t-22)/31);
        Vector3 ear=eye.transform.position;
        var angle=Quaternion.Euler(0,Mathf.Sin(t*.331f+red.Ending)*74,0);
        nearVoice.transform.position=ear-angle*transform.forward*Mathf.Lerp(5.2f,.31f,close);
        distantVoice.transform.position=RedBase+P(2.2f+5.7f*Mathf.Sin(t*.19f),1.27f,12+3.7f*Mathf.Sin(t*.37f));
        nearVoice.pitch=.96f-.145f*close;distantVoice.pitch=.82f+.094f*close;
        if(redNextStep>0&&t>=redNextStep){
            redNextStep=0;
            if(!muted&&t-redStepAt<1){
                redBoot.transform.position=redStepPlace;redBoot.pitch=.81f;
                redBoot.PlayOneShot(Sole(RedWet(redStepPlace)),gait*(.31f+close*.26f));
            }
        }
        if(t>=redReply){
            redReply=t+7.6f+red.Ending*1.4f;
            if(!muted&&!redBoot.isPlaying){
                redBoot.transform.position=ear-transform.forward*2.17f+transform.right*.73f;
                redBoot.pitch=.71f;redBoot.PlayOneShot(Sole(true),gait*.39f);
            }
        }
        if(t>=redNextDrag){
            redNextDrag=t+9+red.Ending*1.4f;
            redDrag.transform.position=RedBase+P(6.61f,.17f,7.18f);
            redDrag.pitch=.84f+.08f*red.Ending;
            if(!muted)redDrag.PlayOneShot(redScrape,.69f*hum);
            redBuzz=t+.4f;
        }
        if(redDrag.isPlaying&&t>redBuzz&&torch.enabled){
            var ray=redDrag.transform.position-ear;
            if(ray.sqrMagnitude<110&&Vector3.Dot(eye.transform.forward,ray.normalized)>.94f)redDrag.Stop();
        }
    }
}

// Field supplies: these are lightweight data records, not additional scenes.
public sealed partial class HdrpWalk {
    const float WrapSeconds=2f;
    int toolMode=-1,stroke,headingStep;
    float wrapping,wrapStart;
    bool HandsBusy=>toolMode>=0||wrapping>0;
    bool trailDirty=true,sendTrail=true;
    int nextSign;
    Light viewFill;
    readonly Mesh[] fieldMeshes=new Mesh[4],glyph=new Mesh[3];
    readonly Material[] fieldCoats=new Material[4];
    Material freshLight,chalkDust,traceGhost;
    Transform toolGhost;
    MeshFilter ghostFace;
    int ghostType=-1;
    TrailSign candidate=new TrailSign();
    bool aimed;
    int MySide=>pairRun&&!LanPair.Host?1:0;
    int HereRoom=>inDepot?-2:stream.Inside?stream.Kind:-1;
    Transform RoomAnchor=>inDepot?depot:stream.Inside&&activeLeaf?activeLeaf.transform:art;
    bool InRoom(TrailSign m)=>m.room==HereRoom&&(m.room<0||m.cx==stream.Cell.x&&m.cz==stream.Cell.y);
    static void BackupEntryV2(string file){
        if(!System.IO.File.Exists(file)||new System.IO.FileInfo(file).Length>200000)return;
        string raw=System.IO.File.ReadAllText(file);
        if(!raw.Contains("\"version\":2")&&!raw.Contains("\"version\": 2"))return;
        var old=JsonUtility.FromJson<CrossingSave>(raw);
        if(old==null||old.version!=2)return;
        var dest=file+".before-tools.bak";
        if(System.IO.File.Exists(dest)){
            if(System.IO.File.ReadAllText(dest)==raw)return;
            dest=file+"."+Guid.NewGuid().ToString("N")+".before-tools.bak";
        }
        System.IO.File.Copy(file,dest,false);
        if(System.IO.File.ReadAllText(dest)!=raw)throw new System.IO.IOException("Entry backup mismatch");
    }

    // The original source GLBs are not needed at runtime. Share the meshes between
    // inventory, active tool and props; only the inner tube changes on activation.
    void ToolLibrary(){
        if(fieldMeshes[0])return;
        var blob=Resources.Load<TextAsset>("SurveyTools");
        if(!blob)throw new System.IO.FileNotFoundException("SurveyTools");
        using var r=new System.IO.BinaryReader(new System.IO.MemoryStream(blob.bytes));
        if(r.ReadInt32()!=0x31564c53)throw new System.IO.InvalidDataException("SurveyTools header");
        string[] labels={"Chalk","Carton","Sleeve","Core"};
        for(int i=0;i<4;i++){
            var label="Trail / "+labels[i];
            fieldMeshes[i]=StockMesh(r,label);
            var m=fieldCoats[i]=Finish(label,Color.white,i<2?.12f:.48f,i==2?.38f:0);
            m.SetTexture("_BaseColorMap",ReadPhoto(r,0));
        }
        freshLight=Finish("Active / phosphor",RGB(1.6f,14,6.2f),.38f,0,true);
        freshLight.SetTexture("_BaseColorMap",fieldCoats[3].GetTexture("_BaseColorMap"));
        traceGhost=Finish("Placement / ghost",RGB(.12f,.42f,.31f),.12f,0,true);
        traceGhost.SetColor("_BaseColor",RGB(.055f,.17f,.13f));
        chalkDust=Finish("Chalk / strokes",RGB(.96f,.94f,.87f),.06f);
    }
    Transform ToolProp(Transform parent,int k,Vector3 loc,bool rest,bool lit=false,bool preview=false){
        ToolLibrary();
        var root=NodeAt(parent,k==4?"Survey chalk":"Chemical light",loc);
        Transform Piece(int i,Vector3 at)=>Part(root,fieldMeshes[i],preview?traceGhost:i==3&&lit?freshLight:fieldCoats[i],at,Vector3.one);
        if(k==4){
            if(rest)Piece(1,Vector3.zero);
            else Piece(0,P(0,.04f,0));
        }else{
            Piece(2,P(0,.075f,0));Piece(3,P(0,.075f,0));
            if(rest){
                root.localRotation=Quaternion.Euler(0,24,90);
                root.localPosition+=P(.0685f,.011f,-.0305f);
                if(lit)Lamp(root,P(.075f,.075f,0),1.65f,2.35f,false,RGB(.24f,1,.52f));
            }
        }
        return root;
    }
    Mesh ChalkShape(int type){
        if(glyph[type])return glyph[type];
        // Paper-grain edge and skips, with one shared mesh per symbol.
        var points=new List<Vector3>();var tris=new List<int>();
        var rng=new System.Random(997+type);
        float Jitter()=>((float)rng.NextDouble()-.5f)*.004f;
        void Line(float ax,float ay,float bx,float by){
            var a=P(-ax,ay,0);var b=P(-bx,by,0);var d=(b-a).normalized;
            var across=P(-d.y,d.x,0);
            for(int k=-1;k<=1;k++){
                int count=22,prev=-1;
                for(int j=0;j<=count;j++){
                    var t=Vector3.Lerp(a,b,(float)j/count)+across*(k*.009f+Jitter());
                    float width=k==0?.008f+Jitter():.0013f;
                    int at=points.Count;
                    points.Add(t-across*width);points.Add(t+across*width);
                    if(prev>=0&&(k==0||rng.Next(4)!=0)){
                        tris.Add(prev);tris.Add(at);tris.Add(prev+1);
                        tris.Add(prev+1);tris.Add(at);tris.Add(at+1);
                    }
                    prev=at;
                }
            }
        }
        if(type==0){Line(-.135f,0,.13f,0);Line(.034f,.079f,.13f,0);Line(.034f,-.079f,.13f,0);}
        if(type==1){Line(-.09f,.102f,.093f,-.1f);Line(.095f,.1f,-.09f,-.1f);}
        if(type==2){Line(-.112f,.015f,-.037f,-.075f);Line(-.037f,-.075f,.124f,.09f);}
        var mesh=Keep(new Mesh{name="Chalk mark "+type});
        mesh.SetVertices(points);mesh.SetTriangles(tris,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
        return glyph[type]=mesh;
    }
    static int WallId(BoxCollider box){
        unchecked{
            int h=17;
            void V(Vector3 v){h=31*h+Mathf.RoundToInt(v.x*1000);h=31*h+Mathf.RoundToInt(v.y*1000);h=31*h+Mathf.RoundToInt(v.z*1000);}
            V(box.center);V(box.size);return h==0?1:h;
        }
    }
    bool StaticFace(RaycastHit hit,bool stick){
        if(!(hit.collider is BoxCollider box)||box.attachedRigidbody)return false;
        var t=box.transform;
        if(inDepot){
            if(!t.IsChildOf(depot))return false;
            string name=t.name;
            if(name!="Concrete shell / stock"&&name!="02 | garage"&&name!="03 | freight"&&name!="04 | Sump"&&
               name!="05 | Maintenance"&&name!="06 | relay tunnel"&&name!="09-12 / North yard")return false;
        }else{
            if(stick||stream.Inside&&(!activeLeaf||!t.IsChildOf(activeLeaf.transform)))return false;
            if(!stream.Inside&&!t.name.StartsWith("Collision /",StringComparison.Ordinal))return false;
        }
        if(stick)return hit.normal.y>.97f&&!OnPuddle(hit.point)&&box.size.x>.35f&&box.size.z>.35f&&InsideDock(hit.point-Yard);
        if(Mathf.Abs(hit.normal.y)>.015f||box.size.y<1.35f)return false;
        var p=t.InverseTransformPoint(hit.point)-box.center;
        var n=t.InverseTransformDirection(hit.normal);
        return box.size.y*.5f-Mathf.Abs(p.y)>.15f&&
            (Mathf.Abs(n.x)>.98f?box.size.z*.5f-Mathf.Abs(p.z):box.size.x*.5f-Mathf.Abs(p.x))>.15f;
    }
    bool Locate(TrailSign m,RaycastHit hit,int shape,int turn,int owner){
        if(!StaticFace(hit,shape==3))return false;
        var anchor=RoomAnchor;
        m.room=HereRoom;m.cx=m.room<0?0:stream.Cell.x;m.cz=m.room<0?0:stream.Cell.y;
        m.surface=WallId((BoxCollider)hit.collider);
        m.pos=anchor.InverseTransformPoint(hit.point);m.normal=anchor.InverseTransformDirection(hit.normal);
        m.shape=shape;m.turn=turn;m.owner=owner;m.seconds=shape==3?90:0;m.id=1;
        return m.Valid();
    }
    bool RoomForSign(TrailSign m,bool warn){
        int count=0;
        foreach(var s in shift.trail){
            if((s.room==-2)!=(m.room==-2))continue;
            if((m.shape==3)==(s.shape==3))count++;
            if(InRoom(s)&&(s.pos-m.pos).sqrMagnitude<.095f){
                if(warn)Toast(L("此处已有标记","Too close to another mark"));return false;
            }
        }
        if(count<(m.shape==3?6:32))return true;
        if(warn)Toast(m.shape==3?L("最多同时点亮 6 支","Six active lights maximum"):L("本层已满，瞄准自己的笔迹按 X 擦掉","Limit 32. Aim and press X to erase yours"));
        return false;
    }
    void AddSign(TrailSign m){
        foreach(var s in shift.trail)nextSign=Mathf.Max(nextSign,s.id);
        m.id=++nextSign;shift.trail.Add(m);trailDirty=sendTrail=true;
    }
    bool EraseSign(int id,int owner,Vector3 at){
        for(int i=0;i<shift.trail.Count;i++){
            var s=shift.trail[i];
            if(s.id!=id||s.owner!=owner||s.shape==3||!InRoom(s)||(s.pos-at).sqrMagnitude>.032f)continue;
            shift.trail.RemoveAt(i);trailDirty=sendTrail=true;return true;
        }
        return false;
    }
    // Views never go into a save or a level transfer ticket.
    readonly Dictionary<TrailSign,Transform> visibleSigns=new Dictionary<TrailSign,Transform>();
    readonly List<TrailSign> retire=new List<TrailSign>();
    void SyncSigns(){
        trailDirty=false;
        retire.Clear();
        foreach(var kv in visibleSigns){
            if(InRoom(kv.Key)&&shift.trail.Contains(kv.Key)&&kv.Value){
                if(kv.Key.room<0)continue;
                var anchor=RoomAnchor;
                if((kv.Value.position-anchor.TransformPoint(kv.Key.pos)).sqrMagnitude<.0002f&&
                   Vector3.Dot(kv.Value.forward,anchor.TransformDirection(kv.Key.normal))>.999f)continue;
            }
            if(kv.Value){kv.Value.gameObject.SetActive(false);Destroy(kv.Value.gameObject);}
            retire.Add(kv.Key);
        }
        foreach(var m in retire)visibleSigns.Remove(m);
        foreach(var m in shift.trail){
            if(!InRoom(m)||visibleSigns.ContainsKey(m))continue;
            var anchor=RoomAnchor;
            var origin=anchor.TransformPoint(m.pos);var n=anchor.TransformDirection(m.normal);
            if(!Physics.Raycast(origin+n*.038f,-n,out var h,.076f,~0,QueryTriggerInteraction.Ignore)||
               !StaticFace(h,m.shape==3)||WallId((BoxCollider)h.collider)!=m.surface||Vector3.Dot(n,h.normal)<.999f)continue;
            ToolLibrary();
            Transform t;
            if(m.shape==3)t=ToolProp(art,5,h.point,true,true);
            else{
                t=Part(art,ChalkShape(m.shape),chalkDust,h.point+n*.007f,Vector3.one);
                t.rotation=Quaternion.LookRotation(n)*Quaternion.Euler(0,0,90*m.turn);
                t.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
            }
            visibleSigns[m]=t;
        }
    }
    void EndTools(){
        if(toolGhost)toolGhost.gameObject.SetActive(false);
        bool marking=toolMode==4;
        toolMode=-1;wrapping=0;aimed=false;
        if(marking&&torch)LampPower();
    }
    void Preview(RaycastHit hit){
        ToolLibrary();
        if(ghostType!=toolMode){
            if(toolGhost){toolGhost.gameObject.SetActive(false);Destroy(toolGhost.gameObject);}
            ghostType=toolMode;
            toolGhost=NodeAt(art,"Tool preview",Vector3.zero);
            if(toolMode==5)ToolProp(toolGhost,5,Vector3.zero,true,false,true);
            else ghostFace=Part(toolGhost,ChalkShape(stroke),traceGhost,Vector3.zero,Vector3.one).GetComponent<MeshFilter>();
            foreach(var mesh in toolGhost.GetComponentsInChildren<MeshRenderer>())mesh.shadowCastingMode=ShadowCastingMode.Off;
        }
        if(toolMode==4){
            ghostFace.sharedMesh=ChalkShape(stroke);
            toolGhost.SetPositionAndRotation(hit.point+hit.normal*.009f,Quaternion.LookRotation(hit.normal)*Quaternion.Euler(0,0,90*candidate.turn));
        }else toolGhost.position=hit.point;
        toolGhost.gameObject.SetActive(true);
    }
    void CanOpen(Vector3 point){
        if(!muted&&railKnock)AudioSource.PlayClipAtPoint(railKnock,point,gait*.86f);
        if(!PairFollower)Announce(point,10.5f);
        rummage=.56f;
    }
    void WrapTick(float dt,bool interrupt){
        if(wrapping<=0)return;
        if(interrupt||Dead||shift.blood<wrapStart||shift.bag[2]==0||drop>0||leaving||red.Inside){
            wrapping=0;Toast(L("已中断包扎，绷带保留","Stopped / bandage kept"));return;
        }
        wrapping=Mathf.Max(0,wrapping-dt);
        if(wrapping>0)return;
        shift.bag[2]--;shift.blood=Mathf.Min(100,shift.blood+46);notice=4;
        HandEvent(1,eye.transform.position);Toast(L("包扎完成","Bandaged"));
    }
    void ToolSpent(int k){
        if(!shift.SpendTool(k))return;
        rummage=0;notice=3;
        if(k==5||shift.bag[k]==0)EndTools();
        if(k==5)Toast(L("荧光棒已点亮   /   90 秒","Light active   /   90s"));
        else if(shift.bag[4]==0)Toast(L("粉笔用完了","Out of chalk"));
    }
    void AgeSigns(float dt){
        for(int i=shift.trail.Count-1;i>=0;i--){
            var m=shift.trail[i];
            if(m.shape!=3)continue;
            m.seconds-=dt;
            if(m.seconds<=0){shift.trail.RemoveAt(i);trailDirty=sendTrail=true;}
        }
    }
    void FieldTick(float dt){
        if(!inDepot){
            shift.calm=Mathf.Max(0,shift.calm-dt);
            alertTime=Mathf.Max(0,alertTime-dt);rummage=Mathf.Max(0,rummage-dt);
        }
        if(trailDirty)SyncSigns();
        if(red.Inside||motion.side||drop>0||leaving){EndTools();return;}
        if(wrapping>0){
            WrapTick(dt,travelSpeed>.12f||!motion.ground||Input.GetKeyDown(KeyCode.Space));return;
        }
        if(bagOpen||Drinking||awaitLoot||packBlock||fade>0)return;
        bool erase=Input.GetKeyDown(KeyCode.X);
        if(toolMode<0&&!erase)return;
        if(toolMode==4){
            if(Input.mouseScrollDelta.y!=0)stroke=(stroke+(Input.mouseScrollDelta.y>0?1:2))%3;
            if(stroke==0&&Input.GetKeyDown(KeyCode.Q))headingStep=(headingStep+1)%4;
        }
        var view=eye.transform;
        bool ray=Physics.Raycast(view.position,view.forward,out var h,2.4f,~0,QueryTriggerInteraction.Ignore);
        if(erase&&ray){
            var local=RoomAnchor.InverseTransformPoint(h.point);
            foreach(var m in shift.trail){
                if(!InRoom(m)||m.shape==3||m.owner!=MySide||(m.pos-local).sqrMagnitude>.032f)continue;
                if(!PairRequest(7,m.id,4,m.pos))EraseSign(m.id,MySide,m.pos);
                return;
            }
            Toast(L("请瞄准自己留下的笔迹","Aim at one of your own marks"));return;
        }
        if(toolMode<0)return;
        bool click=Input.GetMouseButtonDown(0);
        aimed=ray&&Locate(candidate,h,toolMode==5?3:stroke,toolMode==4&&stroke==0?headingStep:0,MySide)&&RoomForSign(candidate,click);
        if(!aimed){if(toolGhost)toolGhost.gameObject.SetActive(false);return;}
        Preview(h);
        if(!click||shift.bag[toolMode]<=0)return;
        if(PairRequest(6,candidate.shape+4*candidate.turn,toolMode,candidate.pos))return;
        AddSign(candidate);candidate=new TrailSign();ToolSpent(toolMode);aimed=false;
        if(toolGhost)toolGhost.gameObject.SetActive(false);
    }
    void FieldHUD(float w,float h){
        if(bagOpen)return;
        if(viewFill&&viewFill.enabled)TextAt(w-275,h-136,231,29,L("录像补光  /  共用电池","FILL / shared cell"),15,Amber,TextAnchor.MiddleRight);
        if(wrapping>0){
            TextAt(w/2-240,h-220,480,37,L("正在包扎   /   移动或右键取消","Bandaging   /   Move or RMB to stop"),18,Chalk,TextAnchor.MiddleCenter);
            Fill(w/2-150,h-178,300,3,Thread);Fill(w/2-150,h-178,300*(1-wrapping/WrapSeconds),3,Brass);
        }else if(toolMode>=0){
            Fill(w*.5f-1,h*.5f-1,3,3,aimed?Chalk:Brass);
            var hint=toolMode==5?L("对准干地   /   左键 点亮     右键 收起","Aim at dry floor   /   Click to light     RMB cancel"):
                L("白粉笔 ","Chalk ")+(shift.bag[4]*8-shift.chalkSpent)+L("     左键 落笔   滚轮 换符号   Q 转向   X 擦除   右键 收起","    Click draw   Wheel symbol   Q rotate   X erase   RMB cancel");
            Fill(w*.5f-354,h-219,708,39,new Color(.01f,.01f,.01f,.68f));
            TextAt(w/2-350,h-218,700,37,hint,17,aimed?Chalk:Brass,TextAnchor.MiddleCenter);
        }
    }
    // Only the authority distributes real Level 1 marks. At most 38 x 39 bytes
    // and no level-zero coordinates. The first world frame includes the full set.
    void WriteTrail(System.IO.BinaryWriter w){
        w.Write(sendTrail);
        if(!sendTrail)return;
        int count=0;
        foreach(var s in shift.trail)if(s.room==-2)count++;
        w.Write((byte)count);
        foreach(var s in shift.trail){
            if(s.room!=-2)continue;
            w.Write(s.id);w.Write(s.surface);w.Write((byte)s.shape);w.Write((byte)s.turn);w.Write((byte)s.owner);
            Vec(w,s.pos);Vec(w,s.normal);w.Write(s.seconds);
        }
        sendTrail=false;
    }
    void ReadTrail(System.IO.BinaryReader b){
        if(!b.ReadBoolean())return;
        int count=b.ReadByte();RequirePair(count<=38);
        var list=new List<TrailSign>(count);int lights=0;
        for(int i=0;i<count;i++){
            var s=new TrailSign{room=-2,id=b.ReadInt32(),surface=b.ReadInt32(),shape=b.ReadByte(),turn=b.ReadByte(),
                owner=b.ReadByte(),pos=Place(b),normal=Place(b),seconds=Scalar(b,0,90)};
            RequirePair(s.Valid()&&(i==0||list[i-1].id<s.id));
            if(s.shape==3)lights++;
            // Reuse unchanged objects so another chalk stroke doesn't rebuild every mesh.
            foreach(var old in shift.trail)if(old.room==-2&&old.id==s.id&&old.surface==s.surface&&old.pos==s.pos&&old.shape==s.shape&&old.owner==s.owner&&old.turn==s.turn&&old.normal==s.normal){
                old.seconds=s.seconds;s=old;break;
            }
            list.Add(s);
        }
        RequirePair(lights<=6&&count-lights<=32);
        shift.trail.RemoveAll(t=>t.room==-2);shift.trail.AddRange(list);trailDirty=true;
    }
    readonly int[] peerBag=new int[6];
    int peerWear;
    bool PeerTrail(int op,int item,int kind,Vector3 at){
        if(!InsideDock(at)||kind<4||kind>5)return false;
        Vector3 start=Yard+peerGoal+Vector3.up*(peerCrouch?1.08f:1.62f),v=Yard+at-start;
        if(v.sqrMagnitude>2.95f*2.95f||!Physics.Raycast(start,v.normalized,out var h,v.magnitude+.055f,~0,QueryTriggerInteraction.Ignore)||
           (h.point-Yard-at).sqrMagnitude>.003f)return false;
        if(op==7)return kind==4&&StaticFace(h,false)&&EraseSign(item,1-MySide,at);
        if(peerBag[kind]<=0||item<0||item>15||(item%4==3)!=(kind==5))return false;
        var s=new TrailSign();
        if(!Locate(s,h,item%4,item/4,1-MySide)||!RoomForSign(s,false))return false;
        AddSign(s);return true;
    }
}
