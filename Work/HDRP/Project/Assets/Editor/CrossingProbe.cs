using System;
using UnityEngine;
using UnityEditor.SceneManagement;
using System.Reflection;
using System.IO;
using System.Linq;
public static class CrossingProbe
{
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Level0HDRP/LightRoom.unity",OpenSceneMode.Single);
        var p=UnityEngine.Object.FindFirstObjectByType<HdrpWalk>();
        var b=p.GetComponent<CharacterController>();
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        typeof(HdrpWalk).GetField("body",flags).SetValue(p,b);
        foreach(var s in new[]{"ProbeGaps","InitStream"})typeof(HdrpWalk).GetMethod(s,flags).Invoke(p,null);
        b.enabled=false;Physics.SyncTransforms();
        Debug.Log("XTEST scene=LightRoom validStarts="+HdrpWalk.Starts.Count(HdrpWalk.SafeStart)+" leaves="+p.leaves.Length+" kit="+(Resources.Load<TextAsset>("CanaryKit/Yellow")!=null));
        var h=new EndlessHall(765432);
        for(int z=-32;z<=32;z++)for(int x=-32;x<=32;x++)for(int side=0;side<4;side++){
            var a=new Vector2Int(x,z);var d=h.Neighbour(a,side);
            if(h.Neighbour(d,(side+2)%4)!=a)throw new Exception("topology");
        }
        var san=new Sanity();san.Tick(Sanity.Zone.Hall,60,false);san.Tick(Sanity.Zone.Unlit,60,true);
        Debug.Log("XTEST inverse edges=16900 SAN after 60s hall and 60s paused="+san.Points);
        var room=new Vector3(3.25f,1.26f,-7.45f);
        foreach(var dir in new[]{Vector3.forward,Vector3.right,Vector3.back,Vector3.left}){
            if(Physics.Raycast(room,dir,out var hit,14))Debug.Log("XTEST hit "+hit.point.ToString("F3")+" normal="+hit.normal+" bounds="+hit.collider.bounds);
        }
        var test=typeof(HdrpWalk).GetMethod("CheckCrossing",flags);
        Debug.Log("XTEST journey="+(typeof(HdrpWalk).GetMethod("TickJourney",flags)!=null)+" L1="+(typeof(HdrpWalk).GetMethod("BuildDepot",flags)!=null)+" checkpoint="+(typeof(HdrpWalk).GetMethod("WriteCheckpoint",flags)!=null));
        if(test!=null)test.Invoke(p,null);
        Debug.Log("XTEST end");
    }
}
