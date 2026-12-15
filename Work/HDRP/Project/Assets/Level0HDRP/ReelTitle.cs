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
        LanPair.Close();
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
        if(pairing){PairFrame();return;}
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
        if(accept&&selection==1)PairPanel();
        if(accept&&selection==2)Application.Quit();
    }
    void Ink(Rect r,Color c){GUI.color=c;GUI.DrawTexture(r,Texture2D.whiteTexture);}
    void Print(float x,float y,float width,float height,string s,int size,Font font,Color c,TextAnchor anchor=TextAnchor.MiddleLeft){
        type.font=font;type.fontSize=size;type.alignment=anchor;type.normal.textColor=c;
        GUI.color=Color.white;GUI.Label(new Rect(x,y,width,height),s,type);
    }
    void OnGUI(){
        if(!pairing&&Event.current.type!=EventType.Repaint)return;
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
        if(pairing&&!loading){PairSheet(w,h);GUI.matrix=before;GUI.color=color;return;}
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
            Color col=chosen?Bone:new Color(.74f,.73f,.685f);
            if(chosen)Ink(new Rect(x-44,r.center.y-1,14+18*f,2),Ochre);
            Print(x+f*9,r.y,240,r.height,i==0?"单 人 模 式":i==1?"多 人 模 式":"退 出 游 戏",30,ui,col);
            if(i==1)Print(x+186+f*9,r.y,180,r.height,"局域网 · 双人",16,ui,new Color(.64f,.595f,.486f));
        }
        if(!loading&&LanPair.Notice.Length>0)Print(x,y+266,880,39,LanPair.Notice,19,ui,Ochre);
        float line=h*.907f;
        Ink(new Rect(x,line,23,2),Ochre);
        Print(x+36,line-18,320,36,"现 场 录 像    /    0 1",15,ui,new Color(.68f,.65f,.58f));
        int sec=(int)age;
        Print(w-465,line-18,340,36,$"SP     {sec/3600:00} : {(sec/60)%60:00} : {sec%60:00} : {(int)(age*24)%24:00}",17,mono,new Color(.76f,.71f,.62f),TextAnchor.MiddleRight);
        GUI.matrix=before;
        Ink(screen,new Color(0,0,0,Mathf.Max(dim,1-Mathf.SmoothStep(0,1,age*1.37f))));
        GUI.color=color;
    }
    bool pairing;
    string ticketText="";
    System.Collections.Generic.List<string> adapters;
    int adapter;
    void PairPanel(){
        if(bridge||loading)return;
        LanPair.Notice="";pairing=true;adapters=LanPair.Addresses();adapter=0;ticketText="";
    }
    void PairCancel(){
        if(LanPair.Busy)LanPair.Close();
        else {pairing=false;LanPair.Notice="";Pick(1);}
    }
    void PairFrame(){
        LanPair.Tick();
        if(LanPair.Active){
            Cursor.visible=false;room.PlayOneShot(click,.85f);
            StartCoroutine(Roll(Lobby));return;
        }
        if(Input.GetKeyDown(KeyCode.Escape)){PairCancel();return;}
        if(!LanPair.Busy&&Input.GetKeyDown(KeyCode.Return)&&ticketText.Length>0)LanPair.Join(ticketText);
    }
    void PairSheet(float w,float h){
        if(adapters==null||adapters.Count==0)return;
        float x=X,y=h*.5f-350;
        Ink(new Rect(0,0,w,h),new Color(.008f,.009f,.008f,.42f));
        void Line(float dy){Ink(new Rect(x,y+dy,574,1),new Color(1,.92f,.73f,.21f));}
        bool ButtonAt(float dx,float dy,float width,string name,bool bright=false){
            var rect=new Rect(x+dx,y+dy,width,52);
            bool hot=rect.Contains(Event.current.mousePosition);
            if(hot)Ink(new Rect(rect.x,rect.yMax-2,rect.width,2),Ochre);
            Print(rect.x,rect.y,rect.width,rect.height,name,bright?23:20,ui,hot||bright?Ochre:Bone);
            return GUI.Button(rect,GUIContent.none,GUIStyle.none);
        }
        Print(x,y,560,30,"02    /    L A N      +      C O - O P",17,mono,Ochre);
        Print(x-4,y+44,600,91,"双人探索",58,titleFont,Bone);
        Print(x,y+147,660,36,"同一局域网或 Radmin VPN   ·   先各自脱困，再在 Level 1 会合",18,ui,Bone);
        Line(208);
        if(LanPair.Busy){
            Print(x,y+244,560,36,LanPair.Host?"把邀请地址发给队友":"正在连接",21,ui,Ochre);
            if(LanPair.Host){
                Print(x,y+294,580,68,LanPair.Invite,34,mono,Bone);
                if(ButtonAt(0,383,210,"复制邀请地址",true)){
                    GUIUtility.systemCopyBuffer=LanPair.Invite;LanPair.Notice="已复制，等待队友连接";
                }
            }
        }else{
            Print(x,y+224,590,38,"房主   /   点击地址切换本机网卡",17,ui,Ochre);
            if(ButtonAt(0,271,330,adapters[adapter]+"     ›"))adapter=(adapter+1)%adapters.Count;
            if(ButtonAt(405,271,166,"创建房间",true))LanPair.Create(adapters[adapter]);
            Print(x,y+335,642,30,adapters[adapter]=="127.0.0.1"?"当前为本机测试，异地请选虚拟网卡地址":"使用受信任的私有网络     /     TCP 27761",16,ui,Bone);
            Line(391);
            Print(x,y+412,620,38,"队友   /   填写房主的完整邀请地址",17,ui,Ochre);
            var field=new Rect(x,y+466,345,52);
            Ink(field,new Color(.02f,.02f,.019f,.87f));Ink(new Rect(x,field.yMax,345,1),Ochre);
            GUI.color=Color.white;
            var st=new GUIStyle(GUI.skin.textField){font=mono,fontSize=22,alignment=TextAnchor.MiddleLeft};
            st.normal.background=null;st.focused.background=null;st.hover.background=null;
            st.normal.textColor=st.focused.textColor=st.hover.textColor=Bone;
            ticketText=GUI.TextField(field,ticketText,32,st);
            if(ButtonAt(363,466,74,"粘贴")){var clip=GUIUtility.systemCopyBuffer.Trim();ticketText=clip.Length<=32?clip:"";}
            if(ButtonAt(457,466,129,"加入房间",true))LanPair.Join(ticketText);
        }
        Line(561);Print(x,y+582,739,39,LanPair.Notice,18,ui,Ochre);
        if(ButtonAt(0,659,282,LanPair.Busy?"取消连接    ESC":"返回主菜单    ESC"))PairCancel();
    }
    void OnDestroy(){
        if(room)room.Stop();
        foreach(Object o in new Object[]{tone,click,ui,titleFont,mono,shade})if(o)Destroy(o);
    }
}
