using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEditor.Build;
using UnityEngine.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class LightStudy {
    internal const string ScenePath="Assets/Level0/Level0.unity";
    const string PipelinePath="Assets/Level0/StudyURP.asset";
    const string RendererPath="Assets/Level0/StudyRenderer.asset";

    [InitializeOnLoadMethod]
    static void AfterImport() {
        EditorApplication.delayCall+=FirstOpen;
    }
    static void FirstOpen(){
        if(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || Application.isBatchMode)return;
        if(!File.Exists(ScenePath) || File.Exists(PipelinePath))return;
        Configure();
        var s=EditorSceneManager.GetActiveScene();
        if(s.path=="" && !s.isDirty)EditorSceneManager.OpenScene(ScenePath);
    }
    static void Configure(){
        var pipeline=AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
        if(!pipeline) {
            var rd=AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if(!rd){
                rd=ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rd,RendererPath);
            }
            pipeline=UniversalRenderPipelineAsset.Create(rd);
            pipeline.msaaSampleCount=4;
            pipeline.supportsHDR=false;
            pipeline.renderScale=1f;
            AssetDatabase.CreateAsset(pipeline,PipelinePath);
        }
        var renderer=AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        if(!renderer)throw new BuildFailedException("Level 0 renderer missing");
        if(!renderer.postProcessData){
            renderer.postProcessData=AssetDatabase.LoadAssetAtPath<PostProcessData>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            if(!renderer.postProcessData)throw new BuildFailedException("PostProcessData missing");
            EditorUtility.SetDirty(renderer);
        }
        GraphicsSettings.defaultRenderPipeline=pipeline;
        QualitySettings.renderPipeline=pipeline;
        EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(ScenePath,true)};
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Level 0/1 - Open light study")]
    public static void Setup(){
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        Configure();
        EditorSceneManager.OpenScene(ScenePath);
        Selection.activeObject=Camera.main;
    }
    [MenuItem("Level 0/2 - Build Windows x64")]
    public static void Build(){
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new System.InvalidOperationException("Exit Play mode first.");
        if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        Configure();
        if(!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone,BuildTarget.StandaloneWindows64))
            throw new System.InvalidOperationException("Windows x64 support is unavailable.");
        AssetDatabase.ImportAsset(ScenePath,ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        string dir=Path.GetFullPath(Path.Combine(Application.dataPath,"../Build/Windows"));
        Directory.CreateDirectory(dir);
        string path=Path.Combine(dir,"Level0.exe");
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
            scenes=new[]{ScenePath}, target=BuildTarget.StandaloneWindows64, locationPathName=path,
            options=BuildOptions.CleanBuildCache });
        if(report.summary.result!=BuildResult.Succeeded) throw new System.Exception("Build failed: "+report.summary.result);
        ValidateExport(report);
        Debug.Log("Windows build: "+path);
        if(!Application.isBatchMode)EditorUtility.RevealInFinder(path);
    }
    // Unity can report Succeeded even when it has stripped a missing behaviour.
    static void ValidateExport(BuildReport report){
        foreach(var step in report.steps)
            foreach(var message in step.messages){
                var text=message.content;
                if(!string.IsNullOrEmpty(text) &&
                   (text.Contains("is missing or no valid script is attached") ||
                    (text.Contains("The referenced script") && text.Contains("is missing"))))
                    throw new BuildFailedException(text);
            }
    }
}

// Inspect the actual build scene, without writing to the author's scene.
public sealed class Level0BuildGuard : IProcessSceneWithReport {
    public int callbackOrder => 1000;
    public void OnProcessScene(Scene scene,BuildReport report){
        if(report==null || scene.path!=LightStudy.ScenePath)return;
        Level0Shell shell=null;
        Survey survey=null;
        foreach(var root in scene.GetRootGameObjects()){
            if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(root)!=0)
                throw new BuildFailedException("Missing script on "+root.name+" in "+scene.path);
            if(root.name=="L0 - Gallery shell")shell=root.GetComponent<Level0Shell>();
            if(root.name=="First Person")survey=root.GetComponent<Survey>();
        }
        if(!shell || !shell.isActiveAndEnabled || !shell.layout || !shell.finish)
            throw new BuildFailedException("Level 0 needs an active Level0Shell with layout and material.");
        if(!survey || !survey.isActiveAndEnabled || survey.room!=shell ||
            !survey.TryGetComponent<Camera>(out var camera) || !camera.isActiveAndEnabled)
            throw new BuildFailedException("First Person needs an active Survey and camera linked to the shell.");
        var data=JsonUtility.FromJson<Level0Shell.Layout>(shell.layout.text);
        if(data?.faces==null || data.faces.Length==0 || data.poses==null || data.poses.Length==0)
            throw new BuildFailedException("Level 0 layout is missing geometry or spawn points.");
        foreach(var key in new[]{"WallNormal","WallRough","PileNormal","PileRough","PileColor"}){
            string path="Assets/Resources/Optics/"+key+".jpg";
            var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;
            if(!tex || tex.width<512 || !importer || importer.sRGBTexture!=(key=="PileColor"))
                throw new BuildFailedException("Incorrect material channel: "+key);
        }
        Debug.Log("L0SURFACE five texture channels verified");
        Level0Shell.ValidateHalls(data.height);
        Debug.Log($"L0BIND {shell.name}: Level0Shell, {survey.name}: Survey, room linked, camera active, faces={data.faces.Length}, poses={data.poses.Length}");
    }
}

// These normal maps are sampled as raw, linear XY pairs, not as packed DXT5nm.
internal sealed class HallMaps : AssetPostprocessor {
    void OnPreprocessTexture(){
        if(!assetPath.StartsWith("Assets/Resources/Optics/") || !assetPath.EndsWith(".jpg"))return;
        var t=(TextureImporter)assetImporter;
        t.textureType=TextureImporterType.Default;
        t.sRGBTexture=assetPath.EndsWith("/PileColor.jpg");
        t.isReadable=false;t.mipmapEnabled=true;t.maxTextureSize=1024;
        t.wrapMode=TextureWrapMode.Repeat;t.filterMode=FilterMode.Trilinear;t.anisoLevel=4;
        t.textureCompression=TextureImporterCompression.CompressedHQ;
    }
}
