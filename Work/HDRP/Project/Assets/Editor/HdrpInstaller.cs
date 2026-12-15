using System;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

public static class HdrpInstaller {
    const string Package="com.unity.render-pipelines.high-definition";
    const string Flag="HallStudy/Installing17";
    static AddRequest pending;
    static double start;
    [InitializeOnLoadMethod] static void ContinueAfterImport(){
        if(Application.isBatchMode && SessionState.GetBool(Flag,false)){
            start=EditorApplication.timeSinceStartup;
            EditorApplication.update+=Poll;
        }
    }
    public static void Install(){
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch setup only.");
        if(Available()){Debug.Log("L0UPM HDRP 17.3.0 already installed");EditorApplication.Exit(0);return;}
        SessionState.SetBool(Flag,true);
        start=EditorApplication.timeSinceStartup;
        pending=Client.Add(Package+"@17.3.0");
        EditorApplication.update+=Poll;
    }
    static bool Available(){
        var info=UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/"+Package+"/package.json");
        return info!=null && info.name==Package && info.version=="17.3.0";
    }
    static void Done(int rc){
        EditorApplication.update-=Poll;SessionState.EraseBool(Flag);
        EditorApplication.Exit(rc);
    }
    static void Poll(){
        if(EditorApplication.timeSinceStartup-start>300){Debug.LogError("L0UPM timeout");Done(8);return;}
        if(pending!=null && !pending.IsCompleted)return;
        if(pending!=null && pending.Status==StatusCode.Failure){Debug.LogError("L0UPM "+pending.Error.message);Done(9);return;}
        if(pending!=null || Available()){
            Debug.Log("L0UPM resolved "+Package+"@17.3.0");Done(0);
        }
    }
}

