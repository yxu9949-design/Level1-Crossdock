using System;
using System.Reflection;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEditor.SceneManagement;

public static class CrossingPreview
{
    const BindingFlags N=BindingFlags.NonPublic|BindingFlags.Instance;
    public static void Run()
    {
        var first=GraphicsSettings.defaultRenderPipeline;
        var quality=QualitySettings.renderPipeline;
        try
        {
            var hd=AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>("Assets/Level0HDRP/StudyHD.asset");
            if(!hd)throw new Exception("StudyHD asset missing");
            GraphicsSettings.defaultRenderPipeline=hd;QualitySettings.renderPipeline=hd;
            EditorSceneManager.OpenScene("Assets/Level0HDRP/LightRoom.unity",OpenSceneMode.Single);
            var p=UnityEngine.Object.FindFirstObjectByType<HdrpWalk>();
            var b=p.GetComponent<CharacterController>();var cam=p.eye;
            void Field(string name,object value)=>typeof(HdrpWalk).GetField(name,N).SetValue(p,value);
            void Call(string method,params object[] args)=>typeof(HdrpWalk).GetMethod(method,N).Invoke(p,args);
            Field("body",b);Call("ProbeGaps");Call("InitStream");b.enabled=false;
            Call("InstallHallLight");Call("StartJourney");
            p.torch.enabled=false;p.tape.weight=0;p.seal.SetActive(false);
            Call("MountKit");
            void Shoot(string name,float x,float z,float yaw,float down,bool deck,bool recording)
            {
                p.transform.SetPositionAndRotation(new Vector3(x,.027f,z),Quaternion.Euler(0,yaw,0));
                Field("inDepot",deck);Field("recording",recording);Field("pitch",down);
                p.tape.weight=recording?1:0;
                Call("ShowWorld");Call("ShowSector");Call("HeadPose");Call("RefreshHallLight");
                Physics.SyncTransforms();
                for(int i=0;i<16;i++){Call("TickJourney",.02f,false);Call("FitKit",.02f,false);}
                var rt=RenderTexture.GetTemporary(1152,720,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                var prior=cam.targetTexture;var last=RenderTexture.active;
                var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false,false);
                try
                {
                    cam.targetTexture=rt;
                    HDCamera.GetOrCreate(cam).Reset();
                    for(int i=0;i<5;i++)cam.Render();
                    RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();
                    int luma=0,magenta=0;
                    var pixels=tex.GetPixels32();
                    foreach(var c in pixels){luma+=(c.r+2*c.g+c.b)/4;if(c.r>200&&c.b>200&&c.g<40)magenta++;}
                    var target=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../Checks/"+name+".jpg"));
                    File.WriteAllBytes(target,tex.EncodeToJPG(94));
                    Debug.Log("XVIS "+name+" mean="+luma/pixels.Length+" magenta="+magenta+" bytes="+new FileInfo(target).Length);
                    if(luma/pixels.Length<5||magenta>pixels.Length/30)throw new Exception("Review exposure or shader");
                }
                finally{cam.targetTexture=prior;RenderTexture.active=last;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.DestroyImmediate(tex);}
            }
            Shoot("L0",3.15f,-7.28f,161,4,false,false);
            Shoot("Tape",3.15f,-7.28f,161,4,false,true);
            Shoot("L1",-.56f,307.45f,9,2,true,false);
            Shoot("Supply",5.2f,321.04f,29,7,true,false);
        }
        finally{QualitySettings.renderPipeline=quality;GraphicsSettings.defaultRenderPipeline=first;}
    }
}
