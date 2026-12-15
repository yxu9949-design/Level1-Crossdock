using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

public static class ReelBuild {
    const string Root="Assets/Level0HDRP/";
    public static string[] Scenes(string hall){
        // New scenes, not copies of the baked hall: never serialize its lightmaps
        // or any tile/renderer/collider into Freight, even as an inactive object.
        var source=EditorSceneManager.OpenScene(hall,OpenSceneMode.Single);
        var actor=UnityEngine.Object.FindFirstObjectByType<HdrpWalk>();
        var diffuse=GameObject.Find("Rubber skirting").GetComponent<Renderer>().sharedMaterial;
        var emit=GameObject.Find("Prismatic diffuser").GetComponent<Renderer>().sharedMaterial;
        var deck=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        var p=UnityEngine.Object.Instantiate(actor);
        p.name="Observer / loading dock";
        SceneManager.MoveGameObjectToScene(p.gameObject,deck);
        p.reelSurface=diffuse;p.reelLamp=emit;
        p.whispers=null;p.sockets=null;p.liners=Array.Empty<GameObject>();p.leaves=Array.Empty<GameObject>();
        var latch=new GameObject("Inactive seal anchor");latch.SetActive(false);
        latch.transform.SetParent(p.transform,false);p.seal=latch;
        bool eyeGrade=false;
        foreach(var root in source.GetRootGameObjects()){
            var v=root.GetComponent<Volume>();
            if(!v||!v.isGlobal)continue;
            var copy=UnityEngine.Object.Instantiate(root);
            SceneManager.MoveGameObjectToScene(copy,deck);copy.name=root.name;
            if(v==actor.tape)p.tape=copy.GetComponent<Volume>();
            if(v.sharedProfile&&v.sharedProfile.Has<Exposure>())eyeGrade=true;
        }
        if(!eyeGrade||p.tape.gameObject.scene!=deck||p.eye.gameObject.scene!=deck)throw new Exception("Incomplete observer in Freight");
        var dock=Root+ReelTitle.Dock+".unity";var title=Root+ReelTitle.Leader+".unity";
        if(!EditorSceneManager.SaveScene(deck,dock))throw new Exception("Could not save Freight");
        EditorSceneManager.CloseScene(deck,true);
        EditorSceneManager.OpenScene(dock,OpenSceneMode.Single);
        if(LightmapSettings.lightmaps.Length!=0||UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length!=0)
            throw new Exception("Baked hall leaked into Freight");
        var leader=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var gate=new GameObject("Field tape / leader");gate.AddComponent<ReelTitle>();
        var lens=gate.AddComponent<Camera>();lens.clearFlags=CameraClearFlags.SolidColor;lens.backgroundColor=Color.black;
        lens.cullingMask=0;lens.allowHDR=false;lens.allowMSAA=false;
        var hd=gate.GetComponent<HDAdditionalCameraData>()??gate.AddComponent<HDAdditionalCameraData>();
        hd.volumeLayerMask=0;hd.clearColorMode=HDAdditionalCameraData.ClearColorMode.Color;
        hd.backgroundColorHDR=Color.black;hd.antialiasing=HDAdditionalCameraData.AntialiasingMode.None;
        gate.AddComponent<AudioListener>();
        if(!EditorSceneManager.SaveScene(leader,title))throw new Exception("Could not save Leader");
        Debug.Log("REEL Leader > LightRoom | Freight. Freight authored meshes=0 baked atlases=0");
        return new[]{title,hall,dock};
    }
}
