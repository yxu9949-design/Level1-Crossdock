using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DisallowMultipleComponent,RequireComponent(typeof(Camera))]
public sealed class Survey : MonoBehaviour {
    public Level0Shell room;
    Camera eye;
    CharacterController body;
    AudioSource sound;
    AudioClip drone;
    readonly AudioSource[] feet=new AudioSource[2];
    AudioClip[] boots;
    System.Random footRng=new System.Random();
    int lastBoot=-1,footSide,stepMode;
    float stepNotice;
    readonly TubeRetrofit lamps=new TubeRetrofit();
    float pitch=0,yaw,walk,stepAt,clock,fps;
    int frames;
    bool stats=false,vhs=false,torch,flutter,mute,first=true;
    float notice=6f;
    const float Height=1.61f;
    bool checking;
    Font helpFont;
    UniversalRenderPipelineAsset quality;
    int aaMode;
    float initialScale=1;
    int screenW,screenH;
    float aaNotice;
    readonly SessionMode session=new SessionMode();
    bool paused=>session.Paused;
    int selected;
    bool confirmExit,ready;
    float previousTimeScale=1;
    bool previousAudioPause;
    float tapeSeconds;
    float buzzLevel=.9f;
    GUIStyle largeText, smallText, menuText, rightText, stamp;
    readonly Color gold=new Color(.98f,.80f,.39f);
    readonly Color ivory=new Color(.94f,.925f,.85f);
    readonly Color ink=new Color(.071f,.069f,.057f);
    int menuItems=>confirmExit?2:6;
    void Pause(bool value){
        if(checking || !ready || value==paused)return;
        session.SetPause(value);
        selected=0;confirmExit=false;first=true;notice=0;
        if(value){
            previousTimeScale=Time.timeScale;previousAudioPause=AudioListener.pause;
            Time.timeScale=0f;AudioListener.pause=true;
        }else{
            Time.timeScale=previousTimeScale;AudioListener.pause=previousAudioPause;
            clock=0;frames=0;Apply();
        }
        Lock(!value);
    }
    void OnApplicationFocus(bool focused){if(!focused)Pause(true);}
    void OnApplicationPause(bool suspended){if(suspended)Pause(true);}
    void Activate(int row,int step=1){
        if(!paused)return;
        if(confirmExit){
            if(row==0){confirmExit=false;selected=0;}
            else Application.Quit();
            return;
        }
        switch(row){
            case 0: Pause(false);return;
            case 1: if(session.CanViewSwitch(true))SetView(!vhs);break;
            case 2: ApplyAA((aaMode+step+3)%3);break;
            case 3: stepMode=(stepMode+step+3)%3;break;
            case 4: buzzLevel=step<0?Mathf.Max(0,buzzLevel-.1f):(buzzLevel>.96f?0:Mathf.Min(1,buzzLevel+.1f));break;
            case 5: confirmExit=true;selected=0;return;
        }
        Apply();
    }
    void MenuKeys(){
        if(Input.GetKeyDown(KeyCode.UpArrow))selected=(selected+menuItems-1)%menuItems;
        if(Input.GetKeyDown(KeyCode.DownArrow))selected=(selected+1)%menuItems;
        if(Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter)||Input.GetKeyDown(KeyCode.Space))Activate(selected);
        else if(!confirmExit && selected>0 && selected<5){
            if(Input.GetKeyDown(KeyCode.LeftArrow))Activate(selected,-1);
            else if(Input.GetKeyDown(KeyCode.RightArrow))Activate(selected);
        }
    }
    GUIStyle TextStyle(int size,TextAnchor align,bool bold=false){
        var st=new GUIStyle(GUI.skin.label){alignment=align,fontSize=size,fontStyle=bold?FontStyle.Bold:FontStyle.Normal,clipping=TextClipping.Clip};
        if(helpFont)st.font=helpFont;
        st.normal.textColor=Color.white;st.padding=new RectOffset();
        return st;
    }
    void Styles(){
        if(largeText!=null)return;
        largeText=TextStyle(37,TextAnchor.MiddleLeft,true);
        smallText=TextStyle(14,TextAnchor.MiddleLeft);
        menuText=TextStyle(20,TextAnchor.MiddleLeft);
        rightText=TextStyle(16,TextAnchor.MiddleRight);
        stamp=TextStyle(19,TextAnchor.MiddleLeft,true);
    }
    static void Panel(Rect r,Color c){
        GUI.color=c;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=Color.white;
    }
    static void Caption(Rect r,string s,GUIStyle style,Color c){
        GUI.color=c;GUI.Label(r,s,style);GUI.color=Color.white;
    }
    void PauseMenu(){
        Styles();
        var saved=GUI.matrix;
        Color prior=GUI.color;
        Panel(new Rect(0,0,Screen.width,Screen.height),new Color(.018f,.016f,.01f,.57f));
        float scale=Mathf.Min(Screen.width/520f,Screen.height/638f,Mathf.Max(1,Screen.height/880f));
        float height=confirmExit?366:582;
        var at=new Vector3((Screen.width-456*scale)*.5f,(Screen.height-height*scale)*.5f,0);
        GUI.matrix=Matrix4x4.TRS(at,Quaternion.identity,new Vector3(scale,scale,1));
        Panel(new Rect(6,9,456,height),new Color(0,0,0,.31f));
        Panel(new Rect(0,0,456,height),new Color(.074f,.072f,.06f,.97f));
        Panel(new Rect(0,0,456,3),gold);
        Caption(new Rect(32,23,292,26),"LEVEL  0     /     黄墙之间",smallText,gold);
        Caption(new Rect(306,23,118,26),vhs?"录像机":"肉眼",rightText,ivory);
        Caption(new Rect(30,56,400,60),confirmExit?"退出游戏？":"已暂停",largeText,ivory);
        Caption(new Rect(32,118,405,26),confirmExit?"本次探索不会保存，下次将从新的地点开始。":"移动、时间和环境音均已暂停。",smallText,new Color(.76f,.74f,.67f));
        int clicked=-1;
        for(int i=0;i<menuItems;i++){
            var row=new Rect(26,164+i*56,404,50);
            bool hover=row.Contains(Event.current.mousePosition);
            if(hover && (Event.current.type==EventType.MouseMove || Event.current.type==EventType.MouseDown))selected=i;
            bool focus=i==selected;
            string left,right="";
            if(confirmExit)left=i==0?"返回菜单":"确认退出";
            else switch(i){
                case 0:left="继续探索";right="Esc";break;
                case 1:left="画面模式";right=vhs?"录像机   /   V":"肉眼写实   /   V";break;
                case 2:left="抗锯齿";right=aaMode==0?"高画质":aaMode==1?"原生":"均衡";break;
                case 3:left="脚步声";right=stepMode==0?"标准":stepMode==1?"轻声":"关闭";break;
                case 4:left="荧光灯嗡鸣";right=Mathf.RoundToInt(buzzLevel*100)+" %";break;
                default:left="退出游戏";break;
            }
            Panel(row,focus?gold:new Color(1,1,.9f,hover?.105f:.045f));
            Caption(new Rect(44,row.y,174,50),left,menuText,focus?ink:ivory);
            Caption(new Rect(201,row.y,209,50),right,rightText,focus?ink:gold);
            if(GUI.Button(row,GUIContent.none,GUIStyle.none))clicked=i;
        }
        Panel(new Rect(32,height-66,392,1),new Color(1,1,1,.14f));
        Caption(new Rect(32,height-55,396,38),confirmExit?"Esc 返回    /    回车确认":"单击切换    /    方向键选择或调整    /    回车确认",smallText,ivory);
        GUI.matrix=saved;GUI.color=prior;
        if(clicked>=0){selected=clicked;Activate(clicked);}
    }
    Volume lens;
    VolumeProfile profile;
    LensDistortion distortion;
    ChromaticAberration chroma;
    Vignette rim;
    Bloom glow;
    ColorAdjustments grade;
    void SetupOptics(){
        foreach(var key in new[]{"WallNormal","WallRough","PileNormal","PileRough","PileColor"}){
            var channel=Resources.Load<Texture2D>("Optics/"+key);
            if(channel)Shader.SetGlobalTexture("_"+key,channel);
            else Debug.LogError("Missing Level 0 map: "+key);
        }
        var data=eye.GetUniversalAdditionalCameraData();
        data.renderPostProcessing=true;
        lens=gameObject.AddComponent<Volume>();lens.isGlobal=true;lens.priority=60f;
        profile=ScriptableObject.CreateInstance<VolumeProfile>();
        lens.sharedProfile=profile;
        glow=profile.Add<Bloom>(false);
        glow.threshold.Override(.89f);glow.scatter.Override(.47f);
        grade=profile.Add<ColorAdjustments>(false);
        rim=profile.Add<Vignette>(false);rim.smoothness.Override(.46f);
        distortion=profile.Add<LensDistortion>(false);
        chroma=profile.Add<ChromaticAberration>(false);
        SetView(false);
    }
    void SetView(bool tape){
        vhs=tape;
        if(!profile)return;
        distortion.intensity.Override(tape?-.245f:0);
        distortion.scale.Override(tape?1.055f:1);
        chroma.intensity.Override(tape?.31f:0);
        rim.intensity.Override(tape?.29f:.093f);
        grade.saturation.Override(tape?-18:-3);grade.contrast.Override(tape?14:5);
        grade.postExposure.Override(tape?-.08f:.045f);
        glow.intensity.Override(tape?.34f:.135f);
    }
    void TapeOverlay(){
        Styles();
        float y=Mathf.Max(18,Screen.height*.044f);
        float x=Mathf.Max(18,Screen.width*.034f);
        if(tapeSeconds%1.4f<1.04f)Panel(new Rect(x,y+9,10,10),new Color(1,.24f,.14f));
        Caption(new Rect(x+19,y,110,29),"REC",stamp,Color.white);
        string timer=System.TimeSpan.FromSeconds(tapeSeconds).ToString(@"hh\:mm\:ss");
        Caption(new Rect(x,Screen.height-y-31,220,30),"SP   "+timer,stamp,Color.white);
    }

    // 4K internal target at most for the automatic preset. 4x MSAA remains active.
    static float LampScale(int w,int h,int mode){
        if(mode==1)return 1f;
        float ratio=System.Math.Min(3840f/System.Math.Max(1,w),2160f/System.Math.Max(1,h));
        if(mode==2)ratio=System.Math.Min(1.5f,ratio);
        return System.Math.Max(1f,System.Math.Min(2f,ratio));
    }
    void ApplyAA(int mode){
        aaMode=mode;
        screenW=Screen.width;screenH=Screen.height;
        eye.allowMSAA=true;
        if(quality)quality.renderScale=LampScale(screenW,screenH,aaMode);
        Shader.SetGlobalFloat("_L0LampFilter",aaMode==1?0:1);
    }
    void Start(){
        checking=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-level0-check")>=0;
        eye=GetComponent<Camera>();
        eye.farClipPlane=68f;
        eye.backgroundColor=new Color(.245f,.192f,.098f,1).gamma;
        quality=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if(!quality)quality=GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
        if(quality)initialScale=quality.renderScale;
        ApplyAA(0);
        body=new GameObject("Observer").AddComponent<CharacterController>();
        body.radius=.255f; body.height=1.79f;
        body.center=new Vector3(0,.90f,0); body.skinWidth=.018f;
        body.stepOffset=.12f; body.minMoveDistance=0;
        transform.SetParent(body.transform,false);
        SetupOptics();
        if(checking)Warp(0);else {EnterHall(); Lock(true);}
        Application.targetFrameRate=-1; QualitySettings.vSyncCount=0;
        sound=gameObject.AddComponent<AudioSource>();
        sound.playOnAwake=false; sound.spatialBlend=0; sound.loop=true;
        drone=MakeBallast();
        boots=Resources.LoadAll<AudioClip>("Foley");
        System.Array.Sort(boots,(a,b)=>string.CompareOrdinal(a.name,b.name));
        if(boots.Length<2)Debug.LogWarning("Carpet bank missing; no synthetic fallback.");
        for(int i=0;i<feet.Length;i++){
            var voice=gameObject.AddComponent<AudioSource>();
            voice.playOnAwake=false;voice.loop=false;voice.spatialBlend=0;
            voice.dopplerLevel=0; voice.panStereo=i==0?-.085f:.085f;
            feet[i]=voice;
        }
        lamps.Fit(room);
        lamps.Track(room,transform.position,true);
        sound.clip=drone;
        if(checking){
            Application.runInBackground=true;
            Application.targetFrameRate=120;
            mute=true; notice=0;
            StartCoroutine(CheckRoom());
        }else{
            sound.Play();
            helpFont=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","SimHei"},16);
        }
        Apply();ready=true;
    }
    AudioClip MakeBallast(){
        const int rate=24000;
        var data=new float[rate*4];
        var noise=new System.Random(45);
        float hi=0;
        for(int i=0;i<data.Length;++i){
            float x=i/(float)rate, t=x*Mathf.PI*2f;
            float n=(float)noise.NextDouble()*2-1;
            hi+=.35f*(n-hi);
            float buzz=.023f*Mathf.Sin(t*100)+.012f*Mathf.Sin(t*200)+.006f*Mathf.Sin(t*400)+.008f*Mathf.Sin(t*99.5f);
            data[i]=1.46f*(buzz*(.92f+.08f*Mathf.Sin(t*.5f))+.006f*hi);
        }
        var clip=AudioClip.Create("Ballast",data.Length,1,rate,false);
        clip.SetData(data,0);return clip;
    }
    void AdvanceSteps(float travel,bool fast){
        if(travel<=.0001f)return;
        walk+=travel;
        if(walk<stepAt)return;
        stepAt+=(fast?1.275f:.958f)+((float)footRng.NextDouble()-.5f)*.042f;
        if(boots.Length<2)return;
        int next=footRng.Next(boots.Length-(lastBoot<0?0:1));
        if(lastBoot>=0 && next>=lastBoot)next++;
        lastBoot=next;
        var foot=feet[footSide];
        float swap=footSide==0?-.012f:.012f;
        footSide^=1;
        foot.pitch=(fast?.985f:.904f)+swap+((float)footRng.NextDouble()-.5f)*.073f;
        float level=stepMode==0?1f:(stepMode==1?.48f:0f);
        float gain=(fast?.445f:.312f)*(.93f+.14f*(float)footRng.NextDouble())*level;
        if(!mute&&gain>0f)foot.PlayOneShot(boots[next],gain);
    }
    void EnterHall(){
        body.enabled=false;
        int seed=System.Guid.NewGuid().GetHashCode();
        var start=room.RandomWindow(seed,out yaw);
        Physics.SyncTransforms();
        bool fit=false;
        for(int i=0;i<48;i++){
            // Body is off, support plane is below the padded capsule.
            var p=start+Vector3.up*.297f;var q=start+Vector3.up*1.53f;
            if(!Physics.CheckCapsule(p,q,.284f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)){
                fit=true;break;
            }
            start=room.SafeAlternative(seed,i);
        }
        if(!fit)throw new System.InvalidOperationException("No clear Level 0 spawn in the active cell.");
        body.transform.position=start;
        body.enabled=true; pitch=0;walk=0;stepAt=.6f;
        transform.localPosition=Vector3.up*Height;
        transform.localRotation=Quaternion.Euler(0,yaw,0);
    }
    void Warp(int n){
        if(!checking)return;
        body.enabled=false;
        body.transform.position=room.ResetWindow(n,out yaw);
        body.enabled=true; pitch=0; walk=0;stepAt=.6f;
        transform.localPosition=new Vector3(0,Height,0);
        transform.localRotation=Quaternion.Euler(0,yaw,0);
        lamps.Track(room,transform.position,true);
    }
    static void Lock(bool on){
        Cursor.lockState=on?CursorLockMode.Locked:CursorLockMode.None;
        Cursor.visible=!on;
    }
    void Apply(){
        Shader.SetGlobalFloat("_LabVHS",vhs?1:0);
        Shader.SetGlobalFloat("_LabBeam",torch?1:0);
        Shader.SetGlobalFloat("_LabFlicker",flutter?1:0);
        eye.fieldOfView=vhs?65:61; sound.mute=mute; sound.volume=buzzLevel;
        for(int i=0;i<feet.Length;i++)feet[i].mute=mute||stepMode==2;
    }
    // Only the explicit smoke-test launch captures the game's own framebuffer.
    System.Collections.IEnumerator CheckRoom(){
        yield return null;
        yield return null;
        var folder=System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,"..","TestShots"));
        System.IO.Directory.CreateDirectory(folder);
        var capture=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        int sampleCount=quality?quality.msaaSampleCount:4;
        capture.antiAliasing=sampleCount;
        capture.Create();
        var resolved=RenderTexture.GetTemporary(Screen.width,Screen.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        eye.enabled=false;
        var request=new RenderPipeline.StandardRequest {destination=capture};
        Debug.Log($"L0CHECK camera={eye.name} active={eye.gameObject.activeInHierarchy} culling={eye.cullingMask} visibleMesh={room.GetComponentsInChildren<MeshRenderer>().Length>1} shader={room.finish.shader.name}");
        if(!RenderPipeline.SupportsRenderRequest(eye,request)){
            Debug.LogError("No URP render request support"); Application.Quit(4); yield break;
        }
        int lastHash=0;
        bool bank=boots.Length==3 && lamps.Fitted>0;
        foreach(var boot in boots){
            var raw=new float[boot.samples*boot.channels];
            bool decoded=boot.GetData(raw,0);
            double energy=0; foreach(float sample in raw)energy+=sample*sample;
            double rms=System.Math.Sqrt(energy/raw.Length);
            bank &= decoded && rms>.012 && rms<.18;
            Debug.Log($"L0ASSET {boot.name} samples={boot.samples} Hz={boot.frequency} rms={rms:F4}");
        }
        int prevBoot=-1,hits=0;
        for(int k=0;k<18;k++){
            AdvanceSteps(stepAt-walk+.001f,k>=9);
            bank &= lastBoot>=0 && lastBoot!=prevBoot;
            prevBoot=lastBoot; hits++;
        }
        float stopped=walk; AdvanceSteps(0,false); bank &= stopped==walk;
        Debug.Log($"L0ASSET loaded={boots.Length} triggers={hits} fixtures={lamps.Fitted} valid={bank}");
        lastBoot=-1;footSide=0;
        Physics.SyncTransforms();
        Warp(0);
        float initial=body.transform.position.z;
        body.Move(Vector3.forward*.7f);
        bool moved=body.transform.position.z>initial+.55f;
        for(int j=0;j<55;j++)body.Move(Vector3.back*.1f);
        float wall=body.transform.position.z;
        var rp=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        bool ok=bank && moved && wall > -11.25f && wall < -10.75f && rp!=null && room.finish.shader.isSupported;
        Debug.Log($"L0CHECK meshes={room.GetComponentsInChildren<MeshFilter>().Length} colliders={room.GetComponentsInChildren<BoxCollider>().Length} moved={moved} wallZ={wall:F3} urp={rp!=null} gpu={SystemInfo.graphicsDeviceName}");
        for(int i=0;i<6;i++){
            // Last capture: same camera and lamp, native rendering with original highlights.
            ApplyAA(i==5?1:0);
            Debug.Log($"L0AA view={i+1} scale={rp.renderScale:F2} msaa={capture.antiAliasing} filter={Shader.GetGlobalFloat("_L0LampFilter")}");
            int view=i<3?i:(i==3?2:0);
            Warp(view); torch=i==3; SetView(i==4); Apply();
            yield return new WaitForSecondsRealtime(.45f);
            float t0=Time.realtimeSinceStartup; int n=0;
            do { RenderPipeline.SubmitRenderRequest(eye,request); yield return null; n++; } while(Time.realtimeSinceStartup-t0<1f);
            float avg=n/(Time.realtimeSinceStartup-t0);
            var prev=RenderTexture.active;
            RenderPipeline.SubmitRenderRequest(eye,request);
            Graphics.Blit(capture,resolved);
            RenderTexture.active=resolved;
            var tex=new Texture2D(capture.width,capture.height,TextureFormat.RGB24,false);
            tex.ReadPixels(new Rect(0,0,capture.width,capture.height),0,0,false);
            tex.Apply(false);
            RenderTexture.active=prev;
            int hash=17,lo=255,hi=0;
            Color32[] pix=tex.GetPixels32();
            for(int j=0;j<pix.Length;j+=701){
                var c=pix[j];
                hash=unchecked(hash*31+c.g*257+c.r);
                lo=Mathf.Min(lo,c.g); hi=Mathf.Max(hi,c.g);
            }
            ok=ok && hash!=lastHash && hi-lo>25;
            lastHash=hash;
            Debug.Log($"L0CHECK renderTexture green={lo}..{hi} hash={hash}");
            string name="L0-"+(i+1)+".png";
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder,name),tex.EncodeToPNG());
            Destroy(tex);
            Debug.Log($"L0CHECK {name} {Screen.width}x{Screen.height} pose={view+1} torch={torch} vhs={vhs} sample={avg:F1}");
        }
        eye.targetTexture=null;
        RenderTexture.ReleaseTemporary(resolved);
        capture.Release();
        Destroy(capture);
        Debug.Log(ok?"L0CHECK PASS":"L0CHECK FAILED");
        Application.Quit(ok?0:2);
    }
    void Update(){
        if(checking){
            if(Time.realtimeSinceStartup>75) Application.Quit(3);
            return;
        }
        if(Input.GetKeyDown(KeyCode.Escape)){
            if(paused && confirmExit){confirmExit=false;selected=0;}
            else Pause(!paused);
            return;
        }
        if(paused){MenuKeys();return;}
        if(Cursor.lockState!=CursorLockMode.Locked){Pause(true);return;}
        if(vhs)tapeSeconds+=Time.deltaTime;
        clock+=Time.unscaledDeltaTime; frames++;
        if(clock>=.5f){ fps=frames/clock;frames=0;clock=0; }
        notice-=Time.unscaledDeltaTime;
        stepNotice-=Time.unscaledDeltaTime;
        aaNotice-=Time.unscaledDeltaTime;
        if(screenW!=Screen.width || screenH!=Screen.height)ApplyAA(aaMode);
        if(Input.GetKeyDown(KeyCode.F4)){ ApplyAA((aaMode+1)%3);aaNotice=2.2f; }
        if(Input.GetKeyDown(KeyCode.L)){lamps.Toggle();lamps.Track(room,transform.position,true);}
        if(Input.GetKeyDown(KeyCode.F3)){stepMode=(stepMode+1)%3;stepNotice=2; }
        if(Input.GetKeyDown(KeyCode.F1)){stats=!stats;notice=0;}
        if(Input.GetKeyDown(KeyCode.F2))flutter=!flutter;
        if(Input.GetKeyDown(KeyCode.V) && session.CanViewSwitch(false))SetView(!vhs);
        if(Input.GetKeyDown(KeyCode.F))torch=!torch;
        if(Input.GetKeyDown(KeyCode.M))mute=!mute;
        Apply();
        if(!session.CanWalk(Cursor.lockState==CursorLockMode.Locked))return;
        if(!first){
            yaw+=Input.GetAxisRaw("Mouse X")*1.68f;
            pitch=Mathf.Clamp(pitch-Input.GetAxisRaw("Mouse Y")*1.68f,-84,84);
        }
        first=false;
        transform.localRotation=Quaternion.Euler(pitch,yaw,0);
        var move=new Vector3((Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0),0,
                            (Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0));
        float speed=Input.GetKey(KeyCode.LeftShift)?4.15f:2.12f;
        Vector3 old=body.transform.position;
        body.Move((Quaternion.Euler(0,yaw,0)*move.normalized*speed-Vector3.up*2f)*Mathf.Min(.06f,Time.deltaTime));
        Vector3 diff=body.transform.position-old;diff.y=0;
        float travel=diff.magnitude;
        AdvanceSteps(travel,speed>3f);
        room.Follow(body);
        lamps.Track(room,transform.position);
        float bob=travel>.001f?.012f*Mathf.Sin(8*walk):0;
        transform.localPosition=Vector3.Lerp(transform.localPosition,Vector3.up*(Height+bob),Time.deltaTime*18);
    }
    void OnGUI(){
        if(!Application.isPlaying || checking || !ready)return;
        if(paused){PauseMenu();return;}
        Color original=GUI.color;
        if(vhs)TapeOverlay();
        if(stats){
            var rp=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            string scale=rp?rp.renderScale.ToString("0.00"):"--";
            GUI.Box(new Rect(Screen.width-298,18,280,86),
                $"LEVEL 0     {fps:F0} FPS    {1000/Mathf.Max(1,fps):F1} ms\n"+
                $"{Screen.width} x {Screen.height}    URP x{scale}    DLSS OFF\n"+
                $"{SystemInfo.graphicsDeviceType}  |  {(vhs?"VHS":"EYE")}  |  FLICKER {(flutter?"ON":"OFF")}\n{SystemInfo.graphicsDeviceName}");
        }
        if(aaNotice>0){
            var style=new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleCenter,fontSize=16};
            if(helpFont)style.font=helpFont;
            string mode=aaMode==0?"高画质":aaMode==1?"原生对照":"均衡";
            GUI.Box(new Rect(Screen.width*.5f-158,76,316,38),"灯光抗锯齿 · "+mode+"  "+LampScale(screenW,screenH,aaMode).ToString("0.00")+"×",style);
        }
        if(stepNotice>0){
            var style=new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleCenter,fontSize=16};
            if(helpFont)style.font=helpFont;
            GUI.Box(new Rect(Screen.width*.5f-98,30,196,38),stepMode==0?"脚步声 · 标准":stepMode==1?"脚步声 · 轻声":"脚步声 · 关闭",style);
        }
        if(notice>0){
            Styles();
            var hint=new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleCenter,fontSize=15,wordWrap=true};
            if(helpFont)hint.font=helpFont;
            float width=Mathf.Min(760,Screen.width-30);
            GUI.Box(new Rect((Screen.width-width)*.5f,Screen.height-76,width,54),"WASD 移动    Shift 快走    V 录像机    F 手电    F1 帧率    Esc 暂停",hint);
        }
        GUI.color=original;
    }
    void OnDestroy(){
        if(paused){Time.timeScale=previousTimeScale;AudioListener.pause=previousAudioPause;}
        if(lens)lens.sharedProfile=null;
        if(profile){foreach(var effect in profile.components)if(effect)Destroy(effect);Destroy(profile);}
        Lock(false);
        Shader.SetGlobalFloat("_LabVHS",0); Shader.SetGlobalFloat("_LabBeam",0);
        Shader.SetGlobalFloat("_LabFlicker",0);
        if(helpFont)Destroy(helpFont);
        if(drone)Destroy(drone);
        lamps.Release();
        if(quality)quality.renderScale=initialScale;
        Shader.SetGlobalFloat("_L0LampFilter",0);
    }
}

// Geometry and diffuse map: Ulan Cabanilla, Mounted Fluorescent Lights, Poly Haven (CC0).
// A subset of the diffusers are open-backed tube fixtures. L restores the comparison view.
internal sealed class TubeRetrofit {
    Mesh model;
    GameObject group;
    Material finish;
    public int Fitted {get;private set;}
    public void Fit(Level0Shell room){
        var file=Resources.Load<TextAsset>("Foley/MountedTube");
        var albedo=Resources.Load<Texture2D>("Foley/TubeFinish");
        var shader=Resources.Load<Shader>("Foley/TubeGlass");
        if(!file || !albedo || !shader || !shader.isSupported){
            Debug.LogWarning("Tube assets unavailable. Retaining original panels."); return;
        }
        using(var r=new System.IO.BinaryReader(new System.IO.MemoryStream(file.bytes))){
            int count=r.ReadInt32();
            if(count<=0||count%3!=0||count>60000||count*36L+4!=r.BaseStream.Length)return;
            var pos=new Vector3[count];var normal=new Vector3[count];
            var uv=new Vector2[count];var kind=new Vector2[count];var tri=new int[count];
            for(int i=0;i<count;i++){
                pos[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                normal[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());
                kind[i]=new Vector2(r.ReadSingle(),0); tri[i]=i;
            }
            model=new Mesh{name="PH / mounted fluorescent D"};
            model.vertices=pos;model.normals=normal;model.uv=uv;model.uv2=kind;
            model.triangles=tri;model.RecalculateBounds();
        }
        finish=new Material(shader){mainTexture=albedo};
        group=new GameObject("Poly Haven / near fluorescent fixtures");
        group.transform.SetParent(room.transform,false);
        Shader.SetGlobalFloat("_L0Tubes",1);
    }
    readonly System.Collections.Generic.List<OpenPlan.Lamp> nearby=new System.Collections.Generic.List<OpenPlan.Lamp>();
    readonly System.Collections.Generic.List<MeshRenderer> pool=new System.Collections.Generic.List<MeshRenderer>();
    MaterialPropertyBlock power;
    Vector3 previous;
    bool refresh=true;
    MeshRenderer GetPart(int index){
        if(index<pool.Count)return pool[index];
        var part=new GameObject("Fluorescent fitting "+index);
        part.transform.SetParent(group.transform,false);
        part.transform.localScale=new Vector3(1.154f,1.08f,1.08f);
        part.AddComponent<MeshFilter>().sharedMesh=model;
        var mr=part.AddComponent<MeshRenderer>();mr.sharedMaterial=finish;
        mr.shadowCastingMode=ShadowCastingMode.Off;mr.receiveShadows=false;
        pool.Add(mr);return mr;
    }
    public void Track(Level0Shell room,Vector3 eye,bool warped=false){
        if(!group || !group.activeSelf)return;
        if(!warped && !refresh && (eye-previous).sqrMagnitude<.36f)return;
        refresh=false;previous=eye;
        room.Nearby(eye,nearby);
        if(power==null)power=new MaterialPropertyBlock();
        int n=0;
        foreach(var f in nearby){
            power.SetFloat("_Power",f.power);
            for(int side=-1;side<=1;side+=2){
                var mr=GetPart(n++);
                mr.transform.localPosition=new Vector3(f.x,room.Data.height-.043f,f.z+side*.121f);
                mr.SetPropertyBlock(power);
                mr.enabled=true;
            }
        }
        for(int i=n;i<pool.Count;i++)pool[i].enabled=false;
        Fitted=nearby.Count;
    }
    public void Toggle(){
        if(!group)return;
        group.SetActive(!group.activeSelf);
        Shader.SetGlobalFloat("_L0Tubes",group.activeSelf?1:0);
        refresh=true;
    }
    public void Release(){
        Shader.SetGlobalFloat("_L0Tubes",0);
        if(group)Object.Destroy(group);
        if(model)Object.Destroy(model);
        if(finish)Object.Destroy(finish);
    }
}
// Pure pause policy used by the live controller and the offline input checks.
public sealed class SessionMode {
    public bool Paused {get;private set;}
    public void SetPause(bool value){Paused=value;}
    public bool CanViewSwitch(bool fromMenu){return fromMenu==Paused;}
    public bool CanWalk(bool locked){return !Paused && locked;}
}
