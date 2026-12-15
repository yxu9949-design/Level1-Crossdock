using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Zero-world leader. All routes go via this scene, so the old scene and its
// runtime allocations are retired before we even request the new one.
public sealed class ReelTitle : MonoBehaviour {
    public const string Leader="Leader", Lobby="LightRoom", Dock="Freight";
    static string onward;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Clear(){onward=null;}
    public static void Change(bool deck){
        onward=deck?Dock:Lobby;
        SceneManager.LoadSceneAsync(Leader,LoadSceneMode.Single);
    }
    Texture2D negative,shade;
    Font titleFont,ui,mono;
    GUIStyle type;
    int selection;
    bool loading,bridge;
    float age,dim,focus;
    Vector3 mouse;
    AudioSource room;
    AudioClip tone,click;
    static readonly Color Bone=new Color(.967f,.942f,.86f), Ochre=new Color(.96f,.703f,.317f);
    void Awake(){
        bridge=!string.IsNullOrEmpty(onward);
        QualitySettings.vSyncCount=0;Application.targetFrameRate=60;
        AudioListener.pause=false;Cursor.lockState=CursorLockMode.None;Cursor.visible=!bridge;
        if(bridge){dim=1;return;}
#if !UNITY_EDITOR
        Screen.SetResolution(2560,1600,FullScreenMode.FullScreenWindow);
#endif
        negative=Resources.Load<Texture2D>("Threshold");
        titleFont=Font.CreateDynamicFontFromOSFont(new[]{"STZhongsong","华文中宋","SimSun","Microsoft YaHei"},150);
        ui=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","SimHei"},34);
        mono=Font.CreateDynamicFontFromOSFont(new[]{"Bahnschrift","Consolas"},22);
        mouse=Input.mousePosition;
        shade=new Texture2D(384,240,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
        var mask=new Color32[384*240];
        for(int y=0;y<240;y++)for(int x=0;x<384;x++){
            float u=x/383f,v=y/239f;
            float edge=Mathf.Clamp01(((u-.66f)*(u-.66f)*1.42f+(v-.53f)*(v-.53f)*1.96f));
            float left=Mathf.SmoothStep(.91f,.12f,Mathf.InverseLerp(.175f,.69f,u));
            float bottom=.51f*(1-Mathf.SmoothStep(0,1,v*3.3f));
            mask[y*384+x]=new Color(.017f,.021f,.019f,1-(1-left)*(1-edge*.86f)*(1-bottom));
        }
        shade.SetPixels32(mask);shade.Apply(false,true);
        room=gameObject.AddComponent<AudioSource>();room.loop=true;room.spatialBlend=0;
        var waves=new float[96000];var rng=new System.Random(115);
        for(int i=0;i<waves.Length;i++){
            float t=i/24000f,angle=t*2*Mathf.PI;
            waves[i]=(.38f+.09f*Mathf.Sin(angle*.75f))*(.4f*Mathf.Sin(angle*50)+.07f*Mathf.Sin(angle*100)+.022f*Mathf.Sin(angle*203))+.004f*(float)rng.NextDouble();
        }
        tone=AudioClip.Create("Mains",waves.Length,1,24000,false);tone.SetData(waves,0);
        room.clip=tone;room.volume=0;room.Play();
        waves=new float[1550];
        for(int i=0;i<waves.Length;i++)waves[i]=Mathf.Exp(-i*.004f)*(.4f*Mathf.Sin(i*.192f)+(float)rng.NextDouble()-.5f);
        click=AudioClip.Create("Relay",waves.Length,1,24000,false);click.SetData(waves,0);
    }
    void Start(){if(bridge){string scene=onward;onward=null;StartCoroutine(Roll(scene));}}
    IEnumerator Roll(string scene){
        loading=true;
        if(!bridge){
            while(dim<1){dim=Mathf.Min(1,dim+Time.unscaledDeltaTime*2.4f);yield return null;}
            room.Stop();negative=null;
        }
        yield return null;
        if(bridge)yield return Resources.UnloadUnusedAssets();
        yield return SceneManager.LoadSceneAsync(scene,LoadSceneMode.Single);
    }
    public void Solo(){
        if(loading||bridge)return;
        room.PlayOneShot(click,.85f);Cursor.visible=false;
        StartCoroutine(Roll(HdrpWalk.EntryIsDock()?Dock:Lobby));
    }
    void Pick(int k){
        if(selection==k)return;
        selection=k;focus=0;
        room.PlayOneShot(click,.38f);
    }
    float Scale=>Mathf.Min(Screen.height/1080f,Screen.width/1550f);
    float X=>Screen.width*.114f/Scale;
    float Y=>Screen.height*.51f/Scale;
    Rect Row(int i)=>new Rect(X-45,Y+80*i,365,66);
    void Update(){
        if(bridge)return;
        age+=Mathf.Min(.066f,Time.unscaledDeltaTime);
        room.volume=.31f*Mathf.SmoothStep(0,1,age*.56f)*(1-dim);
        if(loading)return;
        focus=Mathf.MoveTowards(focus,1,Time.unscaledDeltaTime*5.5f);
        if(Input.GetKeyDown(KeyCode.DownArrow)||Input.GetKeyDown(KeyCode.S))Pick((selection+1)%3);
        if(Input.GetKeyDown(KeyCode.UpArrow)||Input.GetKeyDown(KeyCode.W))Pick((selection+2)%3);
        bool press=Input.GetMouseButtonDown(0);
        bool accept=Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter)||Input.GetKeyDown(KeyCode.Space);
        if(press||mouse!=Input.mousePosition){
            mouse=Input.mousePosition;
            var at=new Vector2(mouse.x,Screen.height-mouse.y)/Scale;
            for(int i=0;i<3;i++)if(Row(i).Contains(at)){Pick(i);accept|=press;break;}
        }
        if(Input.GetKeyDown(KeyCode.Escape))Pick(2);
        if(accept&&selection==0)Solo();
        if(accept&&selection==2)Application.Quit();
    }
    void Ink(Rect r,Color c){GUI.color=c;GUI.DrawTexture(r,Texture2D.whiteTexture);}
    void Print(float x,float y,float width,float height,string s,int size,Font font,Color c,TextAnchor anchor=TextAnchor.MiddleLeft){
        type.font=font;type.fontSize=size;type.alignment=anchor;type.normal.textColor=c;
        GUI.color=Color.white;GUI.Label(new Rect(x,y,width,height),s,type);
    }
    void OnGUI(){
        if(Event.current.type!=EventType.Repaint)return;
        var before=GUI.matrix;var color=GUI.color;
        float w=Screen.width,h=Screen.height;
        var screen=new Rect(0,0,w,h);
        if(bridge||dim>=1){
            Ink(screen,Color.black);GUI.color=color;return;
        }
        if(type==null)type=new GUIStyle{clipping=TextClipping.Clip,wordWrap=false};
        Ink(screen,Color.black);
        float flicker=.965f+.017f*Mathf.Sin(age*2.51f)-.075f*Mathf.Pow(Mathf.Max(0,Mathf.Cos(age*1.04f)),170);
        GUI.color=new Color(flicker,.961f*flicker,.889f*flicker,1);
        if(negative){
            float zoom=1.067f+.026f*Mathf.Sin(age*.09f);
            GUI.DrawTexture(new Rect((1-zoom)*w*.45f+w*.011f*Mathf.Sin(age*.15f),(1-zoom)*h*.5f,w*zoom,h*zoom),negative,ScaleMode.ScaleAndCrop);
        }
        GUI.color=Color.white;GUI.DrawTexture(screen,shade);
        GUI.matrix=Matrix4x4.Scale(new Vector3(Scale,Scale,1));w/=Scale;h/=Scale;
        float x=X,y=Y;
        // A single optical plane, with a little airborne dust in the light.
        for(int i=0;i<34;i++){
            float u=.39f+.58f*Mathf.Repeat(i*.371f+age*.0035f,1);
            float v=Mathf.Repeat(.013f*age+i*.619f,1);
            float a=.18f*Mathf.Sin(v*3.14159f)*(.5f+.5f*Mathf.Sin(age*.63f+i*13));
            Ink(new Rect(u*w,v*h,i%3+1,1.5f),new Color(1,.85f,.61f,a));
        }
        Print(x-6,y-335,480,188,"后  室",138,titleFont,Bone);
        Print(x+4,y-155,535,34,"T H E    B A C K R O O M S",19,mono,new Color(.8f,.747f,.629f));
        for(int i=0;i<3;i++){
            var r=Row(i);bool chosen=selection==i;
            float f=chosen?Mathf.SmoothStep(0,1,focus):0;
            Color col=i==1?new Color(.5f,.49f,.448f):chosen?Bone:new Color(.74f,.73f,.685f);
            if(chosen)Ink(new Rect(x-44,r.center.y-1,14+18*f,2),i==1?col:Ochre);
            Print(x+f*9,r.y,240,r.height,i==0?"单 人 模 式":i==1?"多 人 模 式":"退 出 游 戏",30,ui,col);
            if(i==1)Print(x+186+f*9,r.y,180,r.height,"暂未开放",16,ui,new Color(.64f,.595f,.486f));
        }
        float line=h*.907f;
        Ink(new Rect(x,line,23,2),Ochre);
        Print(x+36,line-18,320,36,"现 场 录 像    /    0 1",15,ui,new Color(.68f,.65f,.58f));
        int sec=(int)age;
        Print(w-465,line-18,340,36,$"SP     {sec/3600:00} : {(sec/60)%60:00} : {sec%60:00} : {(int)(age*24)%24:00}",17,mono,new Color(.76f,.71f,.62f),TextAnchor.MiddleRight);
        GUI.matrix=before;
        Ink(screen,new Color(0,0,0,Mathf.Max(dim,1-Mathf.SmoothStep(0,1,age*1.37f))));
        GUI.color=color;
    }
    void OnDestroy(){
        if(room)room.Stop();
        foreach(Object o in new Object[]{tone,click,ui,titleFont,mono,shade})if(o)Destroy(o);
    }
}
