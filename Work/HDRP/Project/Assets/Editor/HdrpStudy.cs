using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

// A staged Windows build, not a conversion of the URP world. The package is 17.3.0.
public static class HdrpStudy
{
    const string Dir="Assets/Level0HDRP/";
    const string Room=Dir+"LightRoom.unity";
    const float Height=2.82f;
    static readonly Vector3 Right=Vector3.right, Up=Vector3.up, Front=Vector3.forward;
    static readonly List<Batch> batches=new List<Batch>();
    static Transform solids;
    static Batch paper, skirting, lip, shadowGap, housing, opal, bright, dim, aluminum, carpet, mineral;

    static T Read<T>(string path) where T:Object
    {
        var item=AssetDatabase.LoadAssetAtPath<T>(path);
        if(!item) throw new BuildFailedException("Missing asset: "+path);
        return item;
    }

    static T Persist<T>(T value,string file) where T:Object
    {
        string path=Dir+file;
        T old=AssetDatabase.LoadAssetAtPath<T>(path);
        if(!old) { AssetDatabase.CreateAsset(value,path); return value; }
        EditorUtility.CopySerialized(value,old);
        EditorUtility.SetDirty(old);
        Object.DestroyImmediate(value);
        return old;
    }

    static HDRenderPipelineAsset Pipeline()
    {
        const string file="StudyHD.asset";
        var asset=AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(Dir+file);
        if(!asset) asset=Persist(ScriptableObject.CreateInstance<HDRenderPipelineAsset>(),file);
        var settings=asset.currentPlatformRenderPipelineSettings;
        settings.lightProbeSystem=RenderPipelineSettings.LightProbeSystem.LegacyLightProbes;
        settings.supportSSAO=true;
        settings.supportSSR=false;
        settings.supportRayTracing=false;
        settings.supportVolumetrics=false;
        settings.supportDecals=false;
        asset.currentPlatformRenderPipelineSettings=settings;
        EditorUtility.SetDirty(asset);
        return asset;
    }

    // Per-surface maps are authored in the editor only; no scan decoding in the player.
    static string Source(string file) => Path.GetFullPath(Path.Combine(Application.dataPath,"../../../Hall30/Scans/",file));
    static Texture2D Raw(string path)
    {
        var raw=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        if(!raw.LoadImage(File.ReadAllBytes(path))) throw new IOException(path);
        raw.wrapMode=TextureWrapMode.Repeat;
        return raw;
    }
    static Texture2D Import(string path,bool srgb,bool normal=false)
    {
        AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        var t=(TextureImporter)AssetImporter.GetAtPath(path);
        t.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
        t.sRGBTexture=srgb;t.textureCompression=TextureImporterCompression.CompressedHQ;
        t.maxTextureSize=4096;t.isReadable=false;t.mipmapEnabled=true;
        t.wrapMode=TextureWrapMode.Repeat;t.anisoLevel=12;t.filterMode=FilterMode.Trilinear;
        t.SaveAndReimport();
        return Read<Texture2D>(path);
    }
    static Texture2D SaveMap(string file,int size,Color32[] data,bool srgb)
    {
        var map=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
        map.SetPixels32(data);map.Apply();
        File.WriteAllBytes(file,srgb?map.EncodeToJPG(96):map.EncodeToPNG());
        Object.DestroyImmediate(map);
        return Import(file,srgb);
    }
    static Texture2D Finish(string name,bool wet=false)
    {
        string dst=Dir+name+(wet?"Damp":"Aged")+".jpg";
        if(File.Exists(dst))return Read<Texture2D>(dst);
        bool wall=name=="Wallpaper",pile=name=="Carpet";
        var pigment=Raw("Assets/Level0/"+name+".png");
        string scan=wall?"decrepit_wallpaper_diff_4k":pile?"dirty_carpet_diff_2k":"plastered_wall_diff_2k";
        var raw=Raw(Source(scan+".jpg"));
        int size=raw.width;
        Color32[] px=raw.GetPixels32();
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            int i=y*size+x;
            float u=(x+.5f)/size,v=(y+.5f)/size;
            var baseCol=pigment.GetPixelBilinear(u,v);
            float lum=(px[i].r*.30f+px[i].g*.55f+px[i].b*.15f);
            if(wall)
            {
                // Paper-roll edges, exposed backing & a damp, darker skirt. Pattern spacing from the URP gallery.
                float seam=Mathf.Min(Mathf.Abs(u-.5f),Mathf.Min(u,1-u))*2.4f;
                float wear=Mathf.Clamp01((v-.79f)*4f)*Mathf.Clamp01((lum-81)/48);
                float exposed=Mathf.Clamp01((lum-129)/52)*(.16f+.84f*wear);
                float shade=Mathf.Clamp(1+(lum-108)*.0056f,.70f,1.20f)*(1-.10f*wear);
                shade*=1-.17f*Mathf.Clamp01(1-seam/.0025f);
                var col=Color.Lerp(baseCol,new Color(.63f,.53f,.37f),exposed);
                baseCol=new Color(col.r*.939f,col.g*.894f,col.b*.835f)*shade;
            }
            else if(pile)
            {
                float fiber=Mathf.Clamp(1+(lum-48)*.008f,.67f,1.60f);
                float wear=wet?Wetness(u,v,baseCol.a):.09f*baseCol.a;
                baseCol=new Color(baseCol.r*.94f,baseCol.g*.935f,baseCol.b*.91f)*fiber*(1-.33f*wear);
            }
            else baseCol*=Mathf.Clamp(.968f+(lum-168)*.005f,.61f,1.09f);
            baseCol.a=1;px[i]=baseCol;
        }
        Object.DestroyImmediate(pigment);Object.DestroyImmediate(raw);
        return SaveMap(dst,size,px,true);
    }
    static float Wetness(float u,float v,float stain)
    {
        float edge=Mathf.Min(Mathf.Min(u,1-u),Mathf.Min(v,1-v));
        float field=Mathf.PerlinNoise(4.5f*u+8.4f,3.1f*v+1.2f);
        return Mathf.SmoothStep(0,1,Mathf.Clamp01((field+.33f*stain-.41f)*3.7f))*Mathf.Clamp01(edge*12);
    }
    static Texture2D Surface(string kind,bool normal)
    {
        bool wall=kind=="Wall",wet=kind=="Wet";
        string slug=wall?"decrepit_wallpaper":"dirty_carpet";
        string path=Dir+(normal&&wet?"Pile":kind)+(normal?"N2.jpg":"M2.png");
        if(File.Exists(path))return Read<Texture2D>(path);
        if(normal)
        {
            File.Copy(Source(slug+"_nor_gl_2k.jpg"),path);
            return Import(path,false,true);
        }
        var rough=Raw(Source(slug+"_rough_2k.jpg"));
        var stain=wet?Raw("Assets/Level0/Carpet.png"):null;
        var px=rough.GetPixels32();int n=rough.width;
        for(int i=0;i<px.Length;i++)
        {
            float u=(i%n+.5f)/n,v=(i/n+.5f)/n;
            float g=1-px[i].r/255f;
            float gloss=wall?.115f+.35f*g:.055f+.28f*g;
            if(wet)gloss+=.46f*Wetness(u,v,stain.GetPixelBilinear(u,v).a);
            px[i]=new Color32(0,255,255,(byte)(gloss*255));
        }
        Object.DestroyImmediate(rough);if(stain)Object.DestroyImmediate(stain);
        return SaveMap(path,n,px,false);
    }

    static readonly bool KeepFinishes=Environment.GetCommandLineArgs().Contains("-keepLevel0Finishes");
    static Material Lit(string name,Color color,float gloss,float metal=0,string texture=null,string surface=null,float emission=0)
    {
        if(KeepFinishes)return Read<Material>(Dir+name+".mat");
        var shader=Shader.Find("HDRP/Lit");
        if(!shader) throw new BuildFailedException("No HDRP/Lit");
        var m=new Material(shader){name=name};
        m.SetColor("_BaseColor",color);
        m.SetFloat("_Metallic",metal);
        m.SetFloat("_Smoothness",gloss);
        if(texture!=null) m.SetTexture("_BaseColorMap",Finish(texture,surface=="Wet"));
        if(surface!=null)
        {
            m.SetTexture("_NormalMap",Surface(surface,true));
            m.SetFloat("_NormalScale",surface=="Wall"?.28f:.87f);
            m.SetTexture("_MaskMap",Surface(surface,false));
            m.SetFloat("_SmoothnessRemapMin",0);m.SetFloat("_SmoothnessRemapMax",1);
        }
        if(emission>0)
        {
            m.SetFloat("_UseEmissiveIntensity",0);
            m.SetFloat("_EmissiveExposureWeight",1);
            m.SetColor("_EmissiveColor",new Color(emission,emission*.964f,emission*.845f,1));
        }
        HDMaterial.ValidateMaterial(m);
        return Persist(m,name+".mat");
    }

    // World-space UVs stay at 2.4 metres per repeat even on short returns.
    // One renderer per finish, with geometry only at actual changes of profile.
    sealed class Batch
    {
        readonly Material material;
        readonly bool cast;
        readonly List<Vector3> points=new List<Vector3>();
        readonly List<Vector3> normals=new List<Vector3>();
        readonly List<Vector2> uv=new List<Vector2>();
        readonly List<int> indices=new List<int>();
        public Batch(Material mat,bool shadow=true) { material=mat; cast=shadow; batches.Add(this); }

        void Vertex(Vector3 p, Vector3 normal)
        {
            points.Add(p); normals.Add(normal);
            if(this==carpet||this==wetPile)uv.Add(new Vector2(p.x,p.z)/3f);
            else if(this==paper)uv.Add(new Vector2(Mathf.Abs(normal.x)>.7f?p.z:p.x,2.82f-p.y)/new Vector2(2.4f,2.82f));
            else uv.Add(new Vector2(p.x,p.z)/2.4f);
        }

        public void Quad(Vector3 corner,Vector3 u,Vector3 v)
        {
            Vector3 n=Vector3.Cross(u,v).normalized;
            int k=points.Count;
            Vertex(corner,n); Vertex(corner+u,n); Vertex(corner+u+v,n); Vertex(corner+v,n);
            indices.Add(k);indices.Add(k+1);indices.Add(k+2);
            indices.Add(k);indices.Add(k+2);indices.Add(k+3);
        }
        public void Box(float x,float y,float z,float w,float h,float d)
        {
            Vector3 a=new Vector3(x-w/2,y-h/2,z-d/2),X=w*Right,Y=h*Up,Z=d*Front;
            Quad(a,Z,Y);Quad(a+X,Y,Z);
            Quad(a,X,Z);Quad(a+Y,Z,X);
            Quad(a,Y,X);Quad(a+Z,X,Y);
        }
        // Octagonal cross-section: the corner chamfer catches grazing light.
        public void Wrap(float x,float z,float width,float depth,float bottom,float top,float r)
        {
            float l=x-width/2,b=z-depth/2,h=x+width/2,t=z+depth/2;
            var ring=new []{new Vector3(l+r,bottom,b),new Vector3(h-r,bottom,b),
                new Vector3(h,bottom,b+r),new Vector3(h,bottom,t-r),
                new Vector3(h-r,bottom,t),new Vector3(l+r,bottom,t),
                new Vector3(l,bottom,t-r),new Vector3(l,bottom,b+r)};
            for(int i=0;i<8;i++) Quad(ring[i],Up*(top-bottom),ring[(i+1)%8]-ring[i]);
        }
        // Each 600 mm panel owns one half of each T-bar. Its rim and face
        // have the same lightmap UVs and renderer, including inside unlit bays.
        // Rings share their edge vertices: no overlapping strips at intersections.
        readonly List<int> rimIndices=new List<int>();
        public void CeilingTile(float x,float z,float ceiling)
        {
            float right=x+.6f, far=z+.6f;
            // The low west ceiling used to end on the visible face at X=-15.
            // Terminate it 5 mm inside the return instead, not across the wall.
            if(ceiling==Low && right> -15.235f)right=-15.235f;
            int k=points.Count;
            void Ring(float inset,float y)
            {
                Vertex(new Vector3(x+inset,y,z+inset),-Up);
                Vertex(new Vector3(right-inset,y,z+inset),-Up);
                Vertex(new Vector3(right-inset,y,far-inset),-Up);
                Vertex(new Vector3(x+inset,y,far-inset),-Up);
            }
            Ring(0,ceiling-.005f);
            Ring(.006f,ceiling-.005f);
            Ring(.009f,ceiling);
            for(int n=k;n<=k+4;n+=4)
            {
                for(int i=0;i<4;i++)
                {
                    int a=n+i,b=n+((i+1)%4);
                    rimIndices.Add(a);rimIndices.Add(b);rimIndices.Add(b+4);
                    rimIndices.Add(a);rimIndices.Add(b+4);rimIndices.Add(a+4);
                }
            }
            indices.Add(k+8);indices.Add(k+9);indices.Add(k+10);
            indices.Add(k+8);indices.Add(k+10);indices.Add(k+11);
        }
        public void Bake()
        {
            if(points.Count==0) return;
            var mesh=new Mesh{name=material.name};
            if(points.Count>65000) mesh.indexFormat=IndexFormat.UInt32;
            mesh.SetVertices(points);mesh.SetNormals(normals);mesh.SetUVs(0,uv);
            bool rim=rimIndices.Count>0;
            mesh.subMeshCount=rim?2:1;
            mesh.SetTriangles(indices,0);
            if(rim)mesh.SetTriangles(rimIndices,1);
            mesh.RecalculateTangents();mesh.RecalculateBounds();
            var obj=new GameObject(material.name);
            if(cast)
            {
                if(this==carpet||this==wetPile||this==mineral||this==stained)
                    mesh.uv2=points.Select(p=>new Vector2(stamp==""?(p.x+36.8f)/77.2f:(p.x+17.2f)/34.4f,stamp==""?(p.z+21.1f)/51.2f:stamp=="Bay 10 - "?(p.z+22)/44:(p.z+17.2f)/34.4f)).ToArray();
                else if(!Unwrapping.GenerateSecondaryUVSet(mesh))throw new BuildFailedException("No UV2: "+material.name);
                GameObjectUtility.SetStaticEditorFlags(obj,StaticEditorFlags.ContributeGI);
            }
            obj.AddComponent<MeshFilter>().sharedMesh=Persist(mesh,stamp+material.name+".asset");
            var renderer=obj.AddComponent<MeshRenderer>();
            if(rim)renderer.sharedMaterials=new[]{material,ceilingTrim};
            else renderer.sharedMaterial=material;
            if(cast){renderer.receiveGI=ReceiveGI.Lightmaps;renderer.scaleInLightmap=this==lip||this==skirting?.55f:1f;}
            renderer.shadowCastingMode=cast?ShadowCastingMode.On:ShadowCastingMode.Off;
        }
    }

    static void Materials()
    {
        batches.Clear();
        carpet=new Batch(Lit("Ochre pile",new Color(.89f,.87f,.83f),.15f,0,"Carpet","Pile"));
        paper=new Batch(Lit("Embossed wallpaper",new Color(.98f,.98f,.95f),.26f,0,"Wallpaper","Wall"));
        oxblood=new Batch(Lit("Oxblood",new Color(.78f,.215f,.205f),.25f,0,"Wallpaper","Wall"));
        mineral=new Batch(Lit("Mineral panels",new Color(.97f,.98f,1),.14f,0,"Tile"));
        skirting=new Batch(Lit("Rubber skirting",new Color(.30f,.255f,.185f),.36f));
        lip=new Batch(Lit("Rounded bead",new Color(.40f,.34f,.235f),.43f));
        shadowGap=new Batch(Lit("Recess",new Color(.115f,.09f,.065f),.19f),false);
        housing=new Batch(Lit("Aged enamel",new Color(.79f,.79f,.73f),.46f,.15f),false);
        // Override the cached finish too when -keepLevel0Finishes is used.
        Color trimColor=new Color(.185f,.171f,.145f);
        ceilingTrim=Lit("Grid tee",trimColor,.14f);
        ceilingTrim.SetColor("_BaseColor",trimColor);
        ceilingTrim.SetFloat("_Metallic",0f);
        ceilingTrim.SetFloat("_Smoothness",.14f);
        ceilingTrim.SetColor("_EmissiveColor",Color.black);
        HDMaterial.ValidateMaterial(ceilingTrim);
        EditorUtility.SetDirty(ceilingTrim);
        aluminum=new Batch(Lit("Brushed trim",new Color(.49f,.48f,.44f),.54f,.49f),false);
        opal=new Batch(Lit("Prismatic diffuser",Color.white,.51f,emission:79),false);
        bright=new Batch(Lit("Twin tubes",Color.white,.34f,emission:159),false);
        dim=new Batch(Lit("Edge falloff",Color.white,.47f,emission:37),false);
        wetPile=new Batch(Lit("Damp pile",new Color(.89f,.87f,.83f),.25f,0,"Carpet","Wet"));
        stained=new Batch(Lit("Seepage",new Color(.68f,.574f,.375f),.09f,0,"Tile"));
        oxidized=new Batch(Lit("Oxide",new Color(.34f,.255f,.128f),.39f,.38f),false);
    }

    static void ColliderAt(float x,float y,float z,float width,float height,float depth)
    {
        if(lining)return;
        var c=solids.gameObject.AddComponent<BoxCollider>();
        c.center=new Vector3(x,y,z);c.size=new Vector3(width,height,depth);
    }
    static void Partition(float x,float z,float w,float d,float top=Height)
    {
        walls.Add(new Bounds(new Vector3(x,1,z),new Vector3(w,2,d)));
        paper.Wrap(x,z,w,d,.008f,top,.018f);
        skirting.Wrap(x,z,w+.035f,d+.035f,.006f,.104f,.018f);
        lip.Wrap(x,z,w+.042f,d+.042f,.100f,.112f,.019f);
        lip.Box(x,.112f,z,w+.032f,.004f,d+.032f);
        shadowGap.Wrap(x,z,w+.051f,d+.051f,0,.019f,.021f);
        shadowGap.Wrap(x,z,w+.017f,d+.017f,top-.014f,top,.013f);
        ColliderAt(x,top/2,z,w+.05f,top,d+.05f);
    }

    static HDAdditionalLightData LightAt(string name,LightType type,Vector3 origin,float intensity,float range,bool shadow)
    {
        var go=new GameObject(name);
        go.transform.position=origin;
        go.transform.rotation=Quaternion.Euler(90,0,0);
        var data=go.AddHDLight(type);
        var light=go.GetComponent<Light>();
        light.lightmapBakeType=LightmapBakeType.Realtime;
        light.range=range;
        if(type==LightType.Rectangle) light.areaSize=new Vector2(1.125f,.522f);
        light.lightUnit=type==LightType.Rectangle?LightUnit.Nits:LightUnit.Candela;
        light.intensity=intensity;
        light.useColorTemperature=true;
        light.colorTemperature=4150;
        data.EnableShadows(shadow);
        if(shadow)
        {
            data.SetShadowResolutionOverride(true);
            data.SetShadowResolution(type==LightType.Rectangle?768:512);
        }
        return data;
    }

    static readonly List<Bounds> walls=new List<Bounds>();
    static int litCount, deadCount;
    static Mesh lampBody,lampTube;
    static Material metal,hot,off;
    static Batch wetPile, oxidized, stained;
    static Material ceilingTrim;
    static bool Occupied(float x,float z,float rx,float rz)
    {
        var area=new Bounds(new Vector3(x,1,z),new Vector3(rx*2,1,rz*2));
        return walls.Any(b=>b.Intersects(area));
    }
    static void LampKit()
    {
        // Poly Haven mounted_fluorescent_lights, mesh D. Converted axes swapped Y/Z.
        using(var r=new BinaryReader(File.OpenRead("Assets/Resources/Foley/MountedTube.bytes")))
        {
            int n=r.ReadInt32();
            if(n<=0||n%3!=0||n*36L+4!=r.BaseStream.Length)throw new IOException("Tube mesh");
            var v=new Vector3[n]; var norm=new Vector3[n];var uv=new Vector2[n];
            var tri=new[]{new List<int>(),new List<int>()};
            for(int i=0;i<n;i++)
            {
                v[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                norm[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());int k=r.ReadSingle()>.5f?1:0;
                if(i%3!=2)continue;
                tri[k].Add(i-2);tri[k].Add(i);tri[k].Add(i-1);
            }
            Mesh Part(int k,string label)
            {
                int[] order=tri[k].ToArray();
                var m=new Mesh{name=label,vertices=order.Select(i=>v[i]).ToArray(),
                    normals=order.Select(i=>norm[i]).ToArray(),uv=order.Select(i=>uv[i]).ToArray()};
                m.triangles=Enumerable.Range(0,order.Length).ToArray();
                m.RecalculateBounds();m.RecalculateTangents();return Persist(m,label+".asset");
            }
            lampBody=Part(0,"PH chassis");lampTube=Part(1,"PH glass");
        }
        metal=Lit("Porcelain sockets",new Color(.87f,.84f,.75f),.37f,.12f);
        metal.SetTexture("_BaseColorMap",Read<Texture2D>("Assets/Resources/Foley/TubeFinish.jpg"));
        HDMaterial.ValidateMaterial(metal);EditorUtility.SetDirty(metal);
        hot=Lit("Cathodes",Color.white,.32f,emission:196);
        off=Lit("Failed tube",new Color(.51f,.49f,.42f),.42f);
    }
    static void PartAt(Transform parent,string name,Mesh mesh,Material mat,Vector3 position)
    {
        var go=new GameObject(name);
        go.transform.SetParent(parent,false);go.transform.localPosition=position;
        go.transform.localScale=new Vector3(1.128f,1,1);
        go.AddComponent<MeshFilter>().sharedMesh=mesh;
        var mr=go.AddComponent<MeshRenderer>();
        mr.sharedMaterial=mat;mr.shadowCastingMode=ShadowCastingMode.Off;
    }
    static void Fixture(float x,float z,float drive,int id,float y=Height)
    {
        bool on=drive>0,open=!on || id%5==2;
        var group=new GameObject(on?"Recessed frame "+id:"Cold tube "+id).transform;
        group.position=new Vector3(x,y,z);
        
        housing.Box(x,y+.074f,z,1.2f,.019f,.60f);
        foreach(int side in new[]{-1,1})
        {
            housing.Box(x,y+.028f,z+side*.285f,1.19f,.102f,.03f);
            housing.Box(x+side*.585f,y+.028f,z,.03f,.098f,.57f);
            aluminum.Box(x,y-.020f,z+side*.266f,1.151f,.013f,.012f);
            aluminum.Box(x+.569f*side,y-.022f,z,.019f,.012f,.54f);
            for(int i=-1;i<=1;i+=2)
                oxidized.Box(x+.442f*i,y-.0265f,z+side*.278f,.037f,.009f,.018f);
            float dist=.128f*side;
            var loc=new Vector3(0,.046f,dist);
            PartAt(group,"Socket",lampBody,metal,loc);
            PartAt(group,"Fluorescent",lampTube,on?hot:off,loc);
            if(!open)
            {
                (drive<1100?dim:opal).Box(x,y-.005f,z+dist,1.11f,.012f,.245f);
                (drive>1670?bright:opal).Box(x,y-.012f,z+dist,1.055f,.006f,.092f);
            }
        }
        if(!open)
        {
            // Fine prism ridges stop short of the metal frame; no floating white panel.
            for(int i=-8;i<=8;i++) dim.Box(x+.062f*i,y-.016f,z,.003f,.003f,.51f);
        }
        else
        {
            for(int i=-3;i<=3;i++) housing.Box(x+.146f*i,y-.012f,z,.009f,.026f,.53f);
        }
        if(!on){deadCount++;return;}
        var data=LightAt("Bay / "+id,LightType.Rectangle,new Vector3(x,y-.058f,z),drive,8.3f,true);
        var light=data.GetComponent<Light>();
        light.colorTemperature=3770+((id*71)%470);
        light.lightmapBakeType=id<200 && (id%3==0 || Mathf.Abs(z+4)<3)?LightmapBakeType.Mixed:LightmapBakeType.Baked;
        light.bounceIntensity=1;
        light.shadowNearPlane=.05f;
        litCount++;
    }
    static void Ceiling()
    {
        // The coordinate system is a 600 mm ceiling grid. A fitting replaces TWO tiles.
        var holes=new HashSet<Vector2Int>();
        int id=0;
        for(int j=3;j<50;j+=6) for(int i=2;i<50;i+=7)
        {
            id++;
            float x=-15+.6f*i,z=-14.7f+.6f*j;
            if(Occupied(x,z,.69f,.40f)) continue;
            bool bad=(x>7.4f && z>2.7f && z<10.2f) || id%13==0 || (x< -9 && z>9);
            float power=bad?0:((id%9==3)?880:1530+((id*257)%565));
            holes.Add(new Vector2Int(i-1,j));holes.Add(new Vector2Int(i,j));
            Fixture(x,z,power,id);
        }
        for(int j=0;j<50;j++)for(int i=0;i<50;i++)
        {
            float x=-15+i*.6f,z=-15+j*.6f;
            if(holes.Contains(new Vector2Int(i,j)))continue;
            int seed=i*37+j*61;
            bool stain=(i>=38 && i<42 && j>=32 && j<34)||seed%149==0;
            (stain?stained:mineral).CeilingTile(x,z,Height);
        }
    }

    // Both connector runs share dimensions, tube IDs and material phase. Opposite
    // elbows block sight of the destination, even looking backwards at the seam.
    static Batch oxblood;
    struct Panel
    {
        public int i,j,id;
        public float drive;
        public Panel(int i,int j,int id,float drive)
        {this.i=i;this.j=j;this.id=id;this.drive=drive;}
    }
    static void Deck(float x0,float z0,int nx,int nz,params Panel[] lamps)
    {
        DeckAt(x0,z0,nx,nz,Height,lamps);
    }
    static void DeckAt(float x0,float z0,int nx,int nz,float ceiling,params Panel[] lamps)
    {
        float w=nx*.6f,d=nz*.6f;
        if(stamp=="Bay 9 - "||stamp=="Bay 15 - ")Terraces(stamp=="Bay 9 - "?-.16f:.16f);
        else
        {
            ColliderAt(x0+w/2,-.12f,z0+d/2,w+.06f,.24f,d+.06f);
            (damp?wetPile:carpet).Quad(new Vector3(x0,0,z0),d*Front,w*Right);
        }
        var holes=new HashSet<Vector2Int>();
        foreach(var lamp in lamps)
        {
            float x=x0+lamp.i*.6f,z=z0+(lamp.j+.5f)*.6f;
            if(Occupied(x,z,.62f,.31f))throw new BuildFailedException("Fixture in wall "+lamp.id+" "+stamp+" x="+x+" z="+z);
            holes.Add(new Vector2Int(lamp.i-1,lamp.j));holes.Add(new Vector2Int(lamp.i,lamp.j));
            Fixture(x,z,lamp.drive,lamp.id,ceiling);
        }
        for(int j=0;j<nz;j++)for(int i=0;i<nx;i++)
        {
            if(!holes.Contains(new Vector2Int(i,j)))
                {
                    if(damp && ((i-9)*(i-9)+(j-14)*(j-14)<35 || (i-24)*(i-24)+(j-6)*(j-6)<13))
                        stained.CeilingTile(x0+i*.6f,z0+j*.6f,ceiling);
                    else mineral.CeilingTile(x0+i*.6f,z0+j*.6f,ceiling);
                }
        }
    }
    static void FoldWings()
    {
        foreach(float c in new[]{18f,-18f})
        {
            Partition(-9.72f,c,.24f,6.0f);Partition(9.72f,c,.24f,6.0f);
            Partition(1.2f,c-1.32f,16.8f,.24f);Partition(-1.2f,c+1.32f,16.8f,.24f);
            // Close the unused side of the void behind each inner wall. These
            // runs are entered on the left from below, and exit right above.
            Partition(-7.08f,c-2.22f,.24f,1.56f);
            Partition(7.08f,c+2.22f,.24f,1.56f);
            Deck(-9.6f,c-3,32,10,new Panel(3,5,90,1050),new Panel(10,5,91,1270),
                 new Panel(16,5,93,1520),new Panel(22,5,94,1270),new Panel(29,5,96,1050));
        }
        Partition(0,-21.12f,19.68f,.24f);
        Partition(-1.2f,21.12f,16.8f,.24f);
        // A pocket reached only when the north passage stops folding.
        // Reuse the actual embossed paper maps, not a red screen effect.
        var yellow=paper;paper=oxblood;
        Partition(-4.92f,25.50f,.24f,9f);Partition(9.72f,25.50f,.24f,9f);
        Partition(2.4f,30.12f,14.88f,.24f);
        Partition(5.7f,23.10f,.6f,3.60f);
        Partition(7.8f,26.10f,3.60f,.6f);
        Partition(1.8f,25.5f,1.20f,1.20f);
        Partition(-1.80f,26.40f,.60f,3.6f);
        Partition(3.90f,28.80f,.6f,2.4f);
        paper=yellow;
        Deck(-4.8f,21,24,15,new Panel(22,3,111,670),new Panel(14,3,114,0),
            new Panel(6,3,115,820),new Panel(3,11,117,485),new Panel(11,11,118,705),
            new Panel(20,11,120,0));
    }

    const float Low=2.28f, Tall=4.02f;

    // Above-eye partitions only. Edging and the underside remain visible from
    // a grazing angle, without extending a full-height collider across the gap.
    static void Header(float x,float z,float w,float d,float bottom,float top)
    {
        paper.Wrap(x,z,w,d,bottom,top,.012f);
        housing.Box(x,bottom-.006f,z,w+.009f,.012f,d+.009f);
        shadowGap.Wrap(x,z,w+.013f,d+.013f,bottom,bottom+.016f,.012f);
        ColliderAt(x,(bottom+top)*.5f,z,w,top-bottom,d);
    }
    static void Cutout(float x,float w)
    {
        const float z=-6.6f;
        Partition(x,z,w,.42f,.98f);
        housing.Box(x,.995f,z,w,.032f,.50f);
        aluminum.Box(x,.973f,z,w,.012f,.49f);
        Header(x,z,w,.42f,2.27f,Tall);
    }

    static void SideOpenings()
    {
        // Two ways in/out per side. Keep the centre and north/south folds intact.
        Partition(-15.12f,-12.6f,.24f,4.8f);
        Partition(-15.12f,-.9f,.24f,13.8f);
        Partition(-15.12f,12.3f,.24f,5.4f);
        Header(-15.12f,7.8f,.24f,3.6f,Low,Height);
        Partition(15.12f,-12.9f,.24f,4.2f,Tall);
        Partition(15.12f,-.3f,.24f,13.8f,Tall);
        Partition(15.12f,12f,.24f,6f,Tall);
        Header(15.12f,-9f,.24f,3.6f,Height,Tall);
        Header(15.12f,7.8f,.24f,2.4f,Height,Tall);
        // A crosspiece visible from the old starting lane, framing the east.
        Header(3,-4.8f,3.6f,.54f,2.32f,Height);
    }

    static void WestWing()
    {
        Partition(-29.52f,-7.62f,.24f,9.24f);
        Partition(-29.52f,-.30f,.24f,.6f);
        Header(-29.52f,-1.8f,.24f,2.4f,PassageTop,Height);
        Partition(-29.52f,6.12f,.24f,12.24f,Low);
        Partition(-22.2f,-12.12f,14.4f,.24f);
        Partition(-22.2f,12.12f,14.4f,.24f,Low);
        // A nested view down four progressively tighter portals. A gap
        // between frames also leads sideways into a separate return path.
        for(int n=0;n<4;n++)
        {
            float x=-17.4f-n*3f, span=3f-n*.36f;
            float a=-9-span*.5f,b=-9+span*.5f;
            Partition(x,(a-12)*.5f,.42f,a+12);
            Partition(x,(b-4.8f)*.5f,.42f,-4.8f-b);
            Header(x,-9,.42f,span,2.42f-.08f*n,Height);
        }
        Partition(-27f,-2.4f,.42f,3);
        Partition(-21.9f,-4.56f,3.42f,.48f);
        Partition(-18f,-1.5f,.48f,3);
        Partition(-22.5f,-1.2f,3,.48f);
        // Low side: switchbacks, a short cut around the end of each fin,
        // and a single failed tube at the far turn.
        Header(-22.2f,-.045f,14.4f,.09f,Low,Height);
        Partition(-25.8f,2.4f,7.2f,.42f,Low);
        Partition(-22.2f,5.4f,7.2f,.42f,Low);
        Partition(-24.3f,8.4f,5.4f,.42f,Low);
        Partition(-18.3f,1.65f,.48f,3.3f,Low);
        Partition(-21.3f,9.3f,.48f,2.22f,Low);
        Deck(-29.4f,-12f,24,20,
            new Panel(2,4,201,1420),new Panel(7,4,202,770),new Panel(12,4,203,1720),
            new Panel(17,4,204,950),new Panel(22,4,205,1510),
            new Panel(3,10,206,1250),new Panel(17,10,207,1290),
            new Panel(2,16,208,1540),new Panel(9,14,209,1370),
            new Panel(16,15,210,1050),new Panel(22,16,211,1580));
        DeckAt(-29.4f,0,24,20,Low,
            new Panel(3,2,212,860),new Panel(11,2,213,1180),new Panel(21,2,214,950),
            new Panel(6,6,215,1200),new Panel(16,6,216,1160),
            new Panel(3,11,217,0),new Panel(10,11,218,970),new Panel(20,11,219,1260),
            new Panel(4,17,220,1020),new Panel(11,17,221,820),new Panel(20,17,222,1370));
    }

    static void EastWing()
    {
        Partition(33.12f,-11.22f,.24f,2.04f,Tall);
        Partition(33.12f,2.22f,.24f,20.04f,Tall);
        Header(33.12f,-9,.24f,2.4f,PassageTop,Tall);
        Partition(24,-12.12f,18,.24f,Tall);
        Partition(24,12.12f,18,.24f,Tall);
        // From the service run the hall is visible across two interior slots.
        // A waist-high solid sill is not a door. Both ends and the middle are open.
        Partition(19.5f,-6.6f,3,.42f,Tall);
        Partition(23.1f,-6.6f,.6f,.42f,Tall);
        Partition(26.4f,-6.6f,.6f,.42f,Tall);
        Partition(30,-6.6f,1.2f,.42f,Tall);
        Cutout(24.75f,2.7f);Cutout(28.05f,2.7f);
        Partition(21.3f,-10.92f,.6f,2.16f,Tall);
        Partition(28.5f,-10.92f,.6f,2.16f,Tall);
        // Break the rhythm with a missing central group, then double the
        // outer piers. A clear long sightline runs through the empty bays.
        float[] xs={19.2f,23.4f,27.6f,31.2f};
        for(int j=0;j<4;j++)for(int i=0;i<4;i++)
        {
            if((j==1 && (i==1||i==2)) || (j==2&&i==2) || (j==3&&i==3))continue;
            float x=xs[i],z=-4.2f+4.2f*j;
            if(i==0 || (j==3 && i==2))
            {
                // A recessed reveal separates a pair of returns on the same pier.
                Partition(x,z-.45f,.72f,.60f,Tall);
                Partition(x,z+.45f,.72f,.60f,Tall);
                Partition(x,z,.42f,.30f,Tall);
            }
            else Partition(x,z,i==3?.60f:1.2f,j%2==0?1.20f:.60f,Tall);
        }
        var lamps=new List<Panel>();
        int id=230;
        foreach(int j in new[]{4,12,19,26,33})
            foreach(int i in new[]{3,10,17,24})
            {
                float drive=j==4?1680:(i==10||i==17?2910:2270);
                if(j==26 && i==24)drive=0;
                lamps.Add(new Panel(i,j,id++,drive));
            }
        DeckAt(15,-12,30,40,Tall,lamps.ToArray());
    }

    static void WingProbes(List<Vector3> probes)
    {
        for(float z=-10.5f;z<12;z+=3)
        {
            for(float x=-28.2f;x< -15.6f;x+=3)
                AddProbeColumn(x,z,z>0?Low:Height,probes);
            for(float x=16.5f;x<33;x+=3)
                AddProbeColumn(x,z,Tall,probes);
        }
    }
    static void AddProbeColumn(float x,float z,float height,List<Vector3> probes)
    {
        if(Occupied(x,z,.35f,.35f))return;
        foreach(float y in new[]{.27f,1.43f,height-.25f})probes.Add(new Vector3(x,y,z));
    }

    // Baked 19.2 m interiors and a common dog-leg. Doors are on a rotational
    // orbit, so every quarter-turn registers against the same four sockets.
    static string stamp="";
    static bool damp;
    const float PassageTop=2.24f;
    // Colliders stay on the permanent shell. The six visual liners are baked
    // in a common, centred frame: either opening can use either matching atlas.
    static bool lining;
    static void Sleeve(float x,float z,int dx,int dz)
    {
        void Solid(float r,float s,float w,float d)
        {
            ColliderAt(x+dx*r-dz*s,PassageTop/2,z+dz*r+dx*s,(dx==0?d:w)+.05f,PassageTop,(dx==0?w:d)+.05f);
        }
        Solid(1.2f,1.2f,2.4f,7.2f);Solid(6,-1.2f,2.4f,7.2f);
        Solid(3.6f,-4.92f,7.2f,.24f);Solid(3.6f,4.92f,7.2f,.24f);
        ColliderAt(x+dx*3.6f,-.12f,z+dz*3.6f,dx==0?9.66f:7.26f,.24f,dx==0?7.26f:9.66f);
        Partition(x+dx*7.32f,z+dz*7.32f,dx==0?10.08f:.24f,dx==0?.24f:10.08f,PassageTop);
    }
    static void Liner(int i)
    {
        bool ns=(i&1)==1;
        int dx=ns?0:1,dz=1-dx;
        void Block(float r,float s,float a,float b)
        {
            Partition(dx*r-dz*s,dz*r+dx*s,ns?b:a,ns?a:b,PassageTop);
        }
        lining=true;
        try
        {
            Block(-2.4f,1.2f,2.4f,7.2f);Block(2.4f,-1.2f,2.4f,7.2f);
            Block(0,-4.92f,7.2f,.24f);Block(0,4.92f,7.2f,.24f);
            damp=i==2||i==3;
            int nx=ns?16:12,nz=ns?12:16;
            int id=301+i*10;
            float a=i==4?0:i==3?450:710,b=i==4?980:i==2?420:720;
            DeckAt(-nx*.3f,-nz*.3f,nx,nz,PassageTop,
                ns?new Panel(4,5,id,a):new Panel(6,4,id,a),
                ns?new Panel(12,6,id+3,b):new Panel(6,11,id+3,b));
        }
        finally{lining=false;damp=false;}
    }
    // Separate carpet treads, no invisible original slab crossing the recess.
    static void Terraces(float step)
    {
        void Pad(float x,float z,float w,float d,float y)
        {
            ColliderAt(x,y-.15f,z,w,.30f,d);
            carpet.Quad(new Vector3(x-w/2,y,z-d/2),d*Front,w*Right);
        }
        float outer=9.6f;
        for(int i=0;i<5;i++)
        {
            float inner=6f-i*.48f, span=outer-inner, mid=(inner+outer)*.5f;
            float y=i*step;
            foreach(int k in new[]{-1,1})
            {
                Pad(0,k*mid,outer*2,span,y);
                Pad(k*mid,0,span,inner*2,y);
                float y2=y+.5f*step;
                skirting.Box(0,y2,k*inner,inner*2,.16f,.012f);
                skirting.Box(k*inner,y2,0,.012f,.16f,inner*2);
            }
            outer=inner;
        }
        Pad(0,0,outer*2,outer*2,step*5);
    }
    static void Counter(float x,float z,float w,float d,float y)
    {
        Partition(x,z,w,d,y-.035f);
        skirting.Box(x,y-.0175f,z,w+.036f,.035f,d+.036f);
        ColliderAt(x,y-.0175f,z,w+.036f,.035f,d+.036f);
    }
    static void Chamber(int kind)
    {
        damp=kind==4;
        float h=new[]{Height,3.36f,2.44f,5.16f,Height,2.52f,Height,Tall,3.12f,3.48f,Height,3.3f,Height,3.66f,Height,4.5f}[kind];
        foreach(var n in EndlessHall.Axes)
        {
            void Side(float s,float length,bool head=false)
            {
                float x=n.x*9.48f-n.y*s,z=n.y*9.48f+n.x*s;
                float w=n.x==0?length:.24f,d=n.x==0?.24f:length;
                if(head)Header(x,z,w,d,PassageTop,h);
                else Partition(x,z,w,d,h);
            }
            if(kind==10&&n.y>0)Side(-5.1f,.6f);else Side(-7.2f,4.8f);
            if(kind==10&&n.y<0)Side(1.5f,7.8f);else Side(3.6f,12);
            Side(-3.6f,2.4f,true);
        }
        void Wall(float x,float z,float w,float d)=>Partition(x,z,w,d,h);
        switch(kind)
        {
            case 0: // staggered half-rooms with a diagonal sightline
                Wall(-4.8f,-2.4f,.42f,8.4f);Wall(-2.4f,1.59f,4.38f,.42f);
                Wall(3.6f,3.6f,.48f,6);Wall(1.2f,-4.2f,5.4f,.42f);
                Wall(6,-3.6f,1.2f,1.2f);Wall(-3,5.4f,1.2f,1.2f);
                break;
            case 1: // deep colonnade, one missing pier
                for(int i=-2;i<=2;i++)for(int j=-2;j<=2;j++)
                    if(i!=1||j!=0)Wall(3*i,3*j,1.02f,1.02f);
                break;
            case 2: // alternating service runs and cross cuts
                for(int i=-2;i<=2;i++)
                    Wall(i*3,(i&1)==0?-1.2f:1.2f,.36f,12);
                break;
            case 3: // wide chamber: keep centre conspicuously empty
                Wall(-6,6,1.2f,1.2f);Wall(-6,-6,1.2f,1.2f);
                break;
            case 4:
                Wall(-1.8f,0,1.2f,8.4f);Wall(3.6f,3,1.2f,6);
                Wall(3.6f,-4.8f,6,.42f);Wall(-5.4f,3.6f,.6f,6);
                break;
            case 5: // just two surviving fixtures on the outer circuit
                Wall(-3,-1.2f,.6f,10.8f);Wall(.9f,3.9f,7.2f,.6f);
                Wall(3,-2.4f,.6f,6);break;
            case 6: // repeated identical bays
                foreach(int i in new[]{-4,4})foreach(int j in new[]{-4,4})
                {
                    Wall(i-2.1f,j,.42f,4.8f);Wall(i+2.1f,j,.42f,4.8f);
                    Wall(i,j+2.19f,3.78f,.42f);
                }
                break;
            case 7: // low crawl of ceiling between full-height abutments
                foreach(float i in new[]{-4.8f,0,4.8f})Wall(i,0,.6f,9.6f);
                foreach(float i in new[]{-2.4f,2.4f})Header(i,0,4.2f,7.2f,2.14f,2.52f);
                break;
            case 8:
                for(int i=0;i<4;i++)
                {
                    var n=EndlessHall.Axes[i];
                    Wall(n.x*4.8f+n.y*1.8f,n.y*4.8f-n.x*1.8f,n.x==0?9.6f:.54f,n.x==0?.54f:9.6f);
                }
                Wall(.6f,.9f,1.8f,1.8f);break;
            case 9: // the centre drops 80 cm; landing on all four sides
                foreach(int s in new[]{-1,1})
                {
                    Wall(6.6f*s,2.4f,1.08f,1.08f);
                    Wall(6.6f*s,-3.6f,1.08f,1.08f);
                    Counter(0,6.54f*s,6,.42f,.96f);
                }
                break;
            case 10: // continuous 43 m axial gallery, two blind ends
                foreach(int s in new[]{-1,1})
                {
                    Wall(9.48f,15.6f*s,.24f,12);Wall(7.5f,21.48f*s,4.2f,.24f);
                    Wall(5.52f,13.8f*s,.24f,15.6f);
                    Wall(3.6f,6.12f*s,3.6f,.24f);
                    Header(7.5f,13.5f*s,3.72f,.4f,2.25f,h);
                    DeckAt(5.4f,s<0?-21.6f:9.6f,7,20,h,
                        new Panel(3,3,1100+s,1120),new Panel(3,10,1110+s,s<0?0:980),
                        new Panel(3,16,1120+s,1300));
                }
                Wall(5.4f,0,.48f,6);
                Wall(-2.4f,1.8f,.48f,9.6f);Wall(-4.8f,-2.76f,4.32f,.48f);
                break;
            case 11: // irregular taper of half walls
                for(int i=0;i<5;i++)
                {
                    float x=-5.4f+i*2.7f;
                    Counter(x,-3.9f+i*.66f,.42f,4.8f+i*.42f,.88f+i*.19f);
                    Wall(x,5.4f-i*.3f,1.02f,2.4f+i*.6f);
                }
                break;
            case 12: // low service hatch: crouch before entering
            case 13: // a raised sill with a room behind it
            case 14: // body-width slot between two deep reveals
            {
                float gap=kind==14?.56f:kind==13?2.4f:1.8f;
                float length=4.8f-gap*.5f;
                foreach(int s in new[]{-1,1})
                {
                    Wall(s*4.56f,.24f,.48f,7.2f);
                    Wall(s*(2.4f+gap*.25f),-3.6f,length,kind==14?1.8f:.48f);
                }
                Wall(0,4.08f,9.6f,.48f);
                if(kind==12)
                {
                    Header(0,-3.6f,gap,1.38f,1.36f,h);
                    Wall(-2.4f,.6f,2.4f,.48f);Wall(2.1f,1.8f,.48f,3.6f);
                    Wall(-6.6f,-4.8f,1.2f,3.6f);
                    Header(0,5.8f,6,.48f,2.28f,h);
                }
                else if(kind==13)
                {
                    Counter(0,-3.6f,gap,.36f,.63f);
                    Counter(-1.5f,.48f,5.4f,.60f,1.1f);
                    Wall(6.6f,3.6f,.60f,6);
                    Wall(5.4f,-5.7f,3.6f,.42f);
                }
                else
                {
                    Wall(-1.8f,1.8f,.6f,4.08f);Wall(1.8f,-.8f,.6f,3.6f);
                    foreach(int s in new[]{-1,1})Counter(6.6f*s,0,.6f,8.4f,1.26f);
                }
                break;
            }
            case 15: // raised island, tall cross beams and low approaches
                foreach(int s in new[]{-1,1})
                {
                    Wall(6.6f*s,0,.72f,6.6f);
                    Header(0,s*2.4f,12.6f,.60f,3.02f,h);
                    Wall(-3*s,6.72f*s,4.2f,.52f);
                }
                break;

        }
        var lamps=new List<Panel>();
        for(int i=4;i<=28;i+=6)for(int j=4;j<=28;j+=6)
        {
            float x=-9.6f+i*.6f,z=-9.6f+(j+.5f)*.6f;
            if((kind==12&&Mathf.Abs(x)<1.6f&&Mathf.Abs(z+3.6f)<1.1f)||
               (kind==12&&Mathf.Abs(x)<3.65f&&Mathf.Abs(z-5.8f)<.62f)||
               (kind==15&&Mathf.Abs(z)-2.4f<.65f&&Mathf.Abs(z)>1.77f)||
               Occupied(x,z,.64f,.34f) || (kind==7 && Mathf.Abs(x)<5&&Mathf.Abs(z)<3.6f))continue;
            int hash=(i*19+j*13+kind*17)%31;
            float power=kind==5?((i==4&&j==4)||(i==28&&j==28)?960f:0):
                (hash==6||hash==14||hash==22?0:(h>4.5f?2320:1200)+hash*18);
            // Give the dense pillars and fins their own off-centre lamp lines below.
            lamps.Add(new Panel(i,j,400+kind*32+lamps.Count,power));
        }
        if(kind==1||kind==2||kind==7)
        {
            lamps.Clear();
            foreach(int i in (kind==7?new[]{4,12,20,28}:new[]{3,8,13,18,23,28}))
                for(int j=4;j<=28;j+=6)
                {
                    float x=-9.6f+i*.6f,z=-9.6f+(j+.5f)*.6f;
                    if(Occupied(x,z,.63f,.32f))continue;
                    lamps.Add(new Panel(i,j,700+kind*32+lamps.Count,kind==7?1830:1180));
                }
        }
        DeckAt(-9.6f,-9.6f,32,32,h,lamps.ToArray());
        damp=false;
    }
    static GameObject Island(string label,Vector3 position,Action fill)
    {
        var scene=SceneManager.GetActiveScene();
        var existing=new HashSet<GameObject>(scene.GetRootGameObjects());
        stamp=label+" - ";
        walls.Clear();Materials();
        solids=new GameObject(label+" bounds").transform;
        fill();
        foreach(var b in batches)b.Bake();
        var items=scene.GetRootGameObjects();
        var root=new GameObject(label);
        foreach(var item in items)if(!existing.Contains(item))item.transform.SetParent(root.transform,false);
        root.transform.position=position;
        stamp="";
        return root;
    }
    static void BakeEndless()
    {
        var p=Object.FindFirstObjectByType<HdrpWalk>();
        p.sockets=Island("Folds",EndlessHall.Stage,()=>{
            foreach(var n in EndlessHall.Axes)Sleeve(n.x*9.6f,n.y*9.6f,n.x,n.y);
        });
        p.leaves=new GameObject[EndlessHall.Count];
        for(int i=0;i<p.leaves.Length;i++)
            p.leaves[i]=Island("Bay "+i,i==10?new Vector3(180,0,60):new Vector3(72+26*(i%3),0,52+26*(i/3)),()=>Chamber(i));
        p.liners=new GameObject[6];
        for(int i=0;i<6;i++)
        {
            var center=i==4?new Vector3(36.6f,0,-5.4f):i==5?new Vector3(-33,0,-5.4f):
                EndlessHall.Stage+new Vector3(EndlessHall.Axes[i].x,0,EndlessHall.Axes[i].y)*13.2f;
            p.liners[i]=Island("Liner "+i,center,()=>Liner(i==5?6:i));
        }
        EditorUtility.SetDirty(p);
    }

    static void Layout()
    {
        walls.Clear();litCount=deadCount=0;
        solids=new GameObject("Collision / 30 x 30 m + flanks").transform;
        ColliderAt(0,-.12f,0,30.6f,.24f,30.6f);
        for(int j=0;j<10;j++)for(int i=0;i<10;i++)
        {
            float x=-15+3*i,z=-15+3*j;
            bool wet=(x>=6&&x<=9&&z>=3&&z<=6)||(x==-6&&z==-3);
            (wet?wetPile:carpet).Quad(new Vector3(x,0,z),3*Front,3*Right);
        }
        // Turned returns at the edges keep the space finite but hide its perimeter.
        Partition(-12.42f,15.12f,5.64f,.24f);Partition(4.02f,15.12f,22.44f,.24f);
        Partition(12.42f,-15.12f,5.64f,.24f);Partition(-4.02f,-15.12f,22.44f,.24f);
        SideOpenings();
        // Broad staggered gallery, with a long diagonal from the starting bay.
        Partition(.6f,-4.8f,1.20f,1.20f);Partition(-4.5f,-4.8f,.60f,1.20f);
        Partition(5.1f,-4.8f,.60f,1.20f);Partition(5.1f,.6f,.60f,1.20f);
        Partition(-4.5f,.6f,.60f,1.20f);Partition(-1.5f,.30f,3f,.6f);
        Partition(.90f,4.8f,.6f,1.2f);Partition(-6f,-10.5f,4.8f,.6f);
        Partition(3.9f,-10.5f,4.2f,.6f);Partition(6.30f,-12f,.6f,3.6f);
        Partition(-.60f,-13.5f,.6f,3f);
        // West dogleg: 1.8 m passage, two entrances, no isolated pocket.
        Partition(-8.1f,-3.3f,.6f,9.0f);Partition(-10.5f,-5.7f,.6f,9);
        Partition(-12.9f,-1.8f,4.2f,.6f);Partition(-9.6f,1.5f,3.6f,.60f);
        Partition(-13.50f,4.5f,3f,.6f);Partition(-6.6f,5.1f,6f,.6f);
        Partition(-3.9f,7.8f,.6f,4.8f);Partition(-9.3f,10.2f,.6f,4.8f);
        // East service aisle: two broken rows of luminaires and a soaked patch.
        Partition(8.7f,-5.70f,.6f,9f);Partition(12.6f,-2.7f,4.8f,.6f);
        Partition(7.8f,1.5f,3.60f,.6f);Partition(5.7f,6.3f,.6f,6.6f);
        Partition(10.50f,5.1f,.60f,5.4f);Partition(9.3f,10.5f,4.2f,.6f);
        // North sequence of offset portals.
        Partition(-.60f,8.1f,3.60f,.6f);Partition(3.30f,11.70f,.6f,6.6f);
        Partition(-3.0f,12.90f,6.0f,.6f);Partition(12.30f,12.9f,.6f,4.2f);
        LampKit();Ceiling();FoldWings();
        WestWing();EastWing();
        Sleeve(33,-5.4f,1,0);Sleeve(-29.4f,-5.4f,-1,0);
        foreach(var b in batches)b.Bake();
        var probes=new List<Vector3>();
        for(float z=-13.5f;z<15;z+=3)for(float x=-13.5f;x<15;x+=3)
        {
            if(Occupied(x,z,.32f,.32f))continue;
            foreach(float h in new[]{.27f,1.43f,2.58f})probes.Add(new Vector3(x,h,z));
        }
        foreach(float z in new[]{-18f,18f,22.5f,25.5f,28.5f})
            for(float x=-8.4f;x<9;x+=2.4f)
            {
                if((z>21 && x< -4.5f)||Occupied(x,z,.3f,.3f))continue;
                foreach(float h in new[]{.27f,1.43f,2.58f})probes.Add(new Vector3(x,h,z));
            }
        WingProbes(probes);
        new GameObject("Bounce samples").AddComponent<LightProbeGroup>().probePositions=probes.ToArray();
        Debug.Log($"L0HD gallery + west 2.28m + east 4.02m: on={litCount} broken={deadCount} probes={probes.Count} wall volumes={walls.Count}");
    }

    static Volume Look(bool tape)
    {
        var go=new GameObject(tape?"Tape / V":"Fixed exposure / eye");
        var layer=go.AddComponent<Volume>();
        layer.isGlobal=true;layer.priority=tape?20:10;layer.weight=tape?0:1;
        string file=Dir+(tape?"Tape.asset":"Exposure.asset");
        var p=AssetDatabase.LoadAssetAtPath<VolumeProfile>(file);
        if(KeepFinishes && p){layer.sharedProfile=p;return layer;}
        if(!p)
        {
            p=ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p,file);
        }
        else
        {
            foreach(var item in p.components) if(item) Object.DestroyImmediate(item,true);
            p.components.Clear();
        }
        if(tape)
        {
            p.Add<FilmGrain>().intensity.Override(.52f);
            p.Add<ChromaticAberration>().intensity.Override(.45f);
            p.Add<Vignette>().intensity.Override(.37f);
            p.Add<ColorAdjustments>().saturation.Override(-24);
            p.Add<LensDistortion>().intensity.Override(-.20f);
        }
        else
        {
            var environment=p.Add<VisualEnvironment>();
            environment.skyType.Override(0);
            environment.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            var grade=p.Add<ColorAdjustments>();
            grade.saturation.Override(-6f);grade.contrast.Override(4f);
            var ev=p.Add<Exposure>();
            ev.mode.Override(ExposureMode.Fixed);
            ev.fixedExposure.Override(6.45f);
            p.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var ao=p.Add<ScreenSpaceAmbientOcclusion>();
            ao.intensity.Override(1.15f);ao.radius.Override(.50f);
            ao.directLightingStrength.Override(.68f);
            var bloom=p.Add<Bloom>();bloom.intensity.Override(.115f);
        }
        foreach(var item in p.components) AssetDatabase.AddObjectToAsset(item,p);
        EditorUtility.SetDirty(p);layer.sharedProfile=p;
        return layer;
    }

    static void Rig()
    {
        var go=new GameObject("Observer / neutral starting point");
        go.transform.position=new Vector3(-1.85f,.045f,-9.37f);
        go.transform.rotation=Quaternion.Euler(0,14,0);
        var body=go.AddComponent<CharacterController>();
        body.height=1.78f;body.radius=.27f;body.center=Up*.89f;body.skinWidth=.026f;
        var head=new GameObject("Eye"){tag="MainCamera"};
        head.transform.SetParent(go.transform,false);head.transform.localPosition=Up*1.62f;
        var cam=head.AddComponent<Camera>();
        cam.fieldOfView=69;cam.nearClipPlane=.034f;cam.farClipPlane=40;
        cam.allowDynamicResolution=false;cam.allowHDR=true;cam.allowMSAA=false;
        var extra=head.AddComponent<HDAdditionalCameraData>();
        extra.antialiasing=HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
        extra.volumeLayerMask=1;
        head.AddComponent<AudioListener>();
        var led=LightAt("Inspection torch",LightType.Spot,Vector3.zero,RedRoomClock.FullCd,RedRoomClock.FullRange,true);
        led.transform.SetParent(head.transform,false);
        led.transform.localPosition=new Vector3(.09f,-.10f,.04f);led.transform.localRotation=Quaternion.identity;
        var light=led.GetComponent<Light>();light.spotAngle=51;light.innerSpotAngle=23;light.enabled=false;
        var player=go.AddComponent<HdrpWalk>();
        player.eye=cam;player.torch=light;
        Look(false);player.tape=Look(true);
    }

    static void BakeRoom(Scene scene)
    {
        var settings=new LightingSettings();
        settings.name="Hall indirect";
        settings.bakedGI=true;settings.realtimeGI=false;
        settings.lightmapper=LightingSettings.Lightmapper.ProgressiveCPU;
        settings.mixedBakeMode=MixedLightingMode.IndirectOnly;
        settings.lightmapMaxSize=2048;settings.lightmapResolution=18;settings.lightmapPadding=4;
        settings.directionalityMode=LightmapsMode.CombinedDirectional;
        settings.directSampleCount=64;settings.indirectSampleCount=160;settings.environmentSampleCount=32;
        settings.maxBounces=4;settings.indirectScale=1.07f;
        settings.ao=true;settings.aoMaxDistance=.32f;settings.aoExponentIndirect=.75f;
        settings.filteringMode=LightingSettings.FilterMode.Auto;
        Lightmapping.lightingSettings=Persist(settings,"Hall indirect.lighting");
        RenderSettings.skybox=null; RenderSettings.ambientMode=AmbientMode.Flat;
        RenderSettings.ambientLight=Color.black;RenderSettings.ambientIntensity=0;
        AssetDatabase.SaveAssets();
        if(!EditorSceneManager.SaveScene(scene,Room)) throw new BuildFailedException(Room);
        var gis=Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Where(m=>GameObjectUtility.AreStaticEditorFlagsSet(m.gameObject,StaticEditorFlags.ContributeGI)).ToList();
        if(gis.Count<5 || gis.Any(m=>!m.GetComponent<MeshFilter>().sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord1)))
            throw new BuildFailedException("Lightmap UV check");
        Debug.Log("L0HD baking GI: "+gis.Count+" static batches, 18 texels/m, 4 bounces");
        if(!Lightmapping.Bake())throw new BuildFailedException("Lightmapping.Bake returned false");
        Debug.Log("L0HD Bake returned true, maps="+LightmapSettings.lightmaps.Length+" data="+AssetDatabase.GetAssetPath(Lightmapping.lightingDataAsset));
        if(LightmapSettings.lightmaps.Length==0 || !Lightmapping.lightingDataAsset)
            throw new BuildFailedException("Lightmap output missing");
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        if(!EditorSceneManager.SaveScene(scene,Room))throw new BuildFailedException("Could not persist lightmaps");
    }

    static void CheckFoldRoutes(HdrpWalk player)
    {
        var cc=player.GetComponent<CharacterController>();
        bool wasEnabled=cc.enabled;
        cc.enabled=false;
        try
        {
            Physics.SyncTransforms();
            foreach(var pose in HdrpWalk.Starts)
                if(!HdrpWalk.SafeStart(pose))throw new BuildFailedException("Unsafe spawn "+pose);
            for(int i=0;i<=6;i++)
                if(!HdrpWalk.SafeStart(HdrpWalk.PracticeStart(i)))
                    throw new BuildFailedException("Blocked test entrance "+i);
            int checks=0;
            foreach(float z in new[]{-18f,18f})
                for(int i=-82;i<=82;i++)
                    for(int j=-4;j<=4;j++)
                    {
                        var point=new Vector3(i*.10f,0,z+j*.2f);
                        if(Physics.CheckCapsule(point+Up*.4f,point+Up*1.45f,.28f,~0,QueryTriggerInteraction.Ignore)
                           || !Physics.Raycast(point+Up*.4f,-Up,.55f,~0,QueryTriggerInteraction.Ignore))
                            throw new BuildFailedException("Bad corridor clearance "+point);
                        checks++;
                    }
            var route=new FoldPath();
            for(int lap=1;lap<=3;lap++)
            {
                route.Traverse(0,0);
                if(route.Traverse(-8.4f,18)!=0)throw new BuildFailedException("Entry misfire");
                float a=route.Traverse(.03f,18.2f);
                if(lap<3)
                {
                    if(a!=-36 || route.Traverse(.03f,-17.8f)!=0 || route.Traverse(-.1f,-17.8f)!=36
                        || route.Traverse(.1f,18.2f)!=-36)
                        throw new BuildFailedException("Forward/reverse fold failed");
                }
                else if(a!=0 || !route.InSpur || route.Traverse(8.4f,23)!=0 ||
                         route.Traverse(-4f,18)!=0 || !route.InSpur || route.Traverse(.03f,18)!=0 ||
                         !route.InSpur || route.Traverse(0,0)!=0 || route.InSpur || route.Passes!=2 ||
                         route.Traverse(.03f,18)!=0 || !route.InSpur)
                    throw new BuildFailedException("Detour/return failed");
            }
            var south=new FoldPath();
            if(south.Traverse(-.01f,-18)!=36 || south.Traverse(-.01f,18)!=0)
                throw new BuildFailedException("Reverse crossing");
            Debug.Log($"L0HD physical starts={HdrpWalk.Starts.Length}, corridor checks={checks}, N-S, S-N, seam reversal, third pass and return OK");
        }
        finally{cc.enabled=wasEnabled;Physics.SyncTransforms();}
    }

    // Install a non-static doorway panel in the existing baked room. No lightmap
    // regeneration and no changes to the traversable gallery before entry.
    static void BindRedRoom()
    {
        const string clipPath=Dir+"RedWhispers.mp3";
        var importer=AssetImporter.GetAtPath(clipPath) as AudioImporter;
        if(!importer)throw new BuildFailedException("Missing whisper audio");
        var audio=importer.defaultSampleSettings;
        if(audio.loadType!=AudioClipLoadType.CompressedInMemory || !importer.forceToMono)
        {
            importer.forceToMono=true;
            audio.loadType=AudioClipLoadType.CompressedInMemory;
            audio.compressionFormat=AudioCompressionFormat.Vorbis;
            audio.quality=.72f;
            importer.defaultSampleSettings=audio;importer.SaveAndReimport();
        }
        var scene=EditorSceneManager.OpenScene(Room,OpenSceneMode.Single);
        var p=Object.FindFirstObjectByType<HdrpWalk>();
        if(!p || !p.torch)throw new BuildFailedException("No active observer");
        p.whispers=Read<AudioClip>(clipPath);
        p.torch.lightUnit=LightUnit.Candela;
        p.torch.intensity=RedRoomClock.FullCd;p.torch.range=RedRoomClock.FullRange;
        if(!p.seal)
        {
            var gate=GameObject.CreatePrimitive(PrimitiveType.Cube);
            gate.name="RedRoomSeal";gate.SetActive(false);
            gate.transform.position=new Vector3(8.4f,Height*.5f,21.12f);
            gate.transform.localScale=new Vector3(2.42f,Height,.23f);
            gate.GetComponent<MeshRenderer>().sharedMaterial=Read<Material>(Dir+"Oxblood.mat");
            var trim=GameObject.CreatePrimitive(PrimitiveType.Cube);
            trim.name="Seal skirting";
            Object.DestroyImmediate(trim.GetComponent<BoxCollider>());
            trim.transform.position=new Vector3(8.4f,.055f,21.12f);
            trim.transform.localScale=new Vector3(2.40f,.11f,.263f);
            trim.GetComponent<MeshRenderer>().sharedMaterial=Read<Material>(Dir+"Rubber skirting.mat");
            trim.transform.SetParent(gate.transform,true);
            p.seal=gate;
        }
        EditorUtility.SetDirty(p);EditorUtility.SetDirty(p.torch);
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene,Room))throw new BuildFailedException("Red room not saved");
    }
    static void CheckRedRoom(HdrpWalk p)
    {
        if(!p.whispers || p.whispers.length<72 || !p.seal || p.seal.activeSelf ||
           !Mathf.Approximately(p.torch.intensity,RedRoomClock.FullCd) ||
           !Mathf.Approximately(p.torch.range,RedRoomClock.FullRange))
            throw new BuildFailedException("Red room references or torch settings incorrect");
        var marker=new Vector3(8.4f,1.12f,20.38f);
        Physics.SyncTransforms();
        if(Physics.Raycast(marker,Front,1.55f))throw new BuildFailedException("Premature red room seal");
        try
        {
            p.seal.SetActive(true);Physics.SyncTransforms();
            for(int i=-9;i<=9;i++)
            {
                var ray=marker+Right*(i*.1f);
                if(!Physics.Raycast(ray,Front,out var hit,1.55f) || hit.collider.gameObject!=p.seal ||
                   hit.point.z+.30f>=21.75f)throw new BuildFailedException("Red room barrier geometry failed");
            }
        }
        finally{p.seal.SetActive(false);Physics.SyncTransforms();}
        var clock=new RedRoomClock();
        if(clock.Enter(true,1,18) || clock.Enter(false,8.4f,22) || clock.Enter(true,8.4f,21.5f) ||
           !clock.Enter(true,8.4f,21.76f))throw new BuildFailedException("Red room threshold");
        clock.SetDread(100,5);
        clock.Tick(25,false);clock.Tick(50,true);
        if(clock.Seconds!=25 || clock.Candela>=810 || clock.Candela<=0 ||
           clock.Voices<=0 || clock.Enter(true,8.4f,22))throw new BuildFailedException("Red room timing");
        clock.Tick(clock.OutAt-clock.Seconds,false);
        if(clock.Candela>0 || clock.Blind || clock.Dead)throw new BuildFailedException("Torch extinction");
        clock.Tick(clock.BlackAt-clock.Seconds,false);
        if(!clock.Blind || clock.Darkness!=1 || clock.Voices!=0 || clock.Dead)throw new BuildFailedException("Blackout");
        clock.Tick(clock.EndAt-clock.Seconds,false);
        if(!clock.Dead||clock.EndAt!=90)throw new BuildFailedException("End state");
        var passage=new RedPassage();
        if(passage.Advance(-3.6f,9.5f,9.7f,23)!=-4.8f ||
           passage.Advance(-3.6f,9.5f,9.7f,29)!=-4.8f ||
           passage.Advance(-3.6f,9.5f,9.7f,34)!=0 || !passage.Shortcut)
            throw new BuildFailedException("West return");
        passage.Advance(7.5f,14,15,38);
        if(!passage.Deep||!passage.Exposed)throw new BuildFailedException("False light");
        var early=new RedRoomClock();early.Enter(true,8.4f,22);early.SetDread(2,0);
        early.Discover(true,true);early.Tick(75,false);
        if(!early.Dead||early.EndAt!=75)throw new BuildFailedException("Dread lower limit");
        Debug.Log($"L0HD red verified: {p.torch.intensity} cd / {p.torch.range}m, whisper {p.whispers.length:F1}s; pause, two west returns, false light, 75-90s death OK");
    }

    static void Verify()
    {
        var scene=EditorSceneManager.OpenScene(Room,OpenSceneMode.Single);
        var meshes=Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        var lights=Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        int rectangles=lights.Count(x=>x.type==LightType.Rectangle && x.shadows!=LightShadows.None && x.intensity>0);
        var player=Object.FindFirstObjectByType<HdrpWalk>();
        if(!scene.IsValid() || !player || !player.eye || !player.torch || !player.tape ||
           player.eye.allowDynamicResolution || !player.eye.GetComponent<HDAdditionalCameraData>() ||
           meshes.Length<10 || meshes.Any(m=>!m.sharedMaterial || m.sharedMaterial.shader.name!="HDRP/Lit" ||
           !m.GetComponent<MeshFilter>().sharedMesh) || rectangles<25 || lights.Any(x=>x.type==LightType.Point) ||
           !Object.FindObjectsByType<Volume>(FindObjectsSortMode.None).Any(v=>v.sharedProfile && v.sharedProfile.Has<Exposure>()))
            throw new BuildFailedException("Incomplete HDRP test room");
        if(!(GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset) ||
            PlayerSettings.defaultScreenWidth!=2560 || PlayerSettings.defaultScreenHeight!=1600)
            throw new BuildFailedException("Invalid HDRP build settings");
        foreach(var box in Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
            if(box.bounds.SqrDistance(player.transform.position+Up*.89f)<.32f*.32f)
                throw new BuildFailedException("Start overlaps a partition");
        CheckFoldRoutes(player);
        CheckRedRoom(player);
        var maps=LightmapSettings.lightmaps;
        var statics=meshes.Where(m=>GameObjectUtility.AreStaticEditorFlagsSet(m.gameObject,StaticEditorFlags.ContributeGI)).ToArray();
        if(maps.Length==0 || maps.Any(m=>!m.lightmapColor) || !Lightmapping.lightingDataAsset || statics.Length<5 ||
           statics.Any(m=>m.lightmapIndex<0 || m.lightmapIndex>=maps.Length))
            throw new BuildFailedException("Reopened scene missing GI");
        Debug.Log($"L0HD reopened maps={maps.Length}, static receivers={statics.Length}, baked={lights.Count(l=>l.lightmapBakeType==LightmapBakeType.Baked)}, mixed={lights.Count(l=>l.lightmapBakeType==LightmapBakeType.Mixed)}");
        Debug.Log($"L0HD verified {Room} HDRP/Lit batches={meshes.Length} shadowed rectangles={rectangles} TAA fixed EV 6.45 2560x1600 FullScreenWindow");
    }

    // BuildPlayer can unload the inactive URP asset. Store paths, never keep
    // UnityEngine.Object handles alive across the build and reuse them afterward.
    static RenderPipelineAsset Reload(string path)
    {
        return string.IsNullOrEmpty(path) ? null : Read<RenderPipelineAsset>(path);
    }

    [MenuItem("Level 0/Build HDRP room (2560x1600)")]
    public static void Build()
    {
        if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var previous=EditorSceneManager.GetSceneManagerSetup();
        string old=AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline);
        if(string.IsNullOrEmpty(old)) throw new BuildFailedException("Open the original URP study first.");
        var level=QualitySettings.GetQualityLevel();
        var oldLevels=new string[QualitySettings.names.Length];
        for(int i=0;i<oldLevels.Length;i++) oldLevels[i]=AssetDatabase.GetAssetPath(QualitySettings.GetRenderPipelineAssetAt(i));
        int width=PlayerSettings.defaultScreenWidth,height=PlayerSettings.defaultScreenHeight;
        string title=PlayerSettings.productName;
        var mode=PlayerSettings.fullScreenMode;
        bool native=PlayerSettings.defaultIsNativeResolution;
        float originalLod=QualitySettings.lodBias;
        bool linear=GraphicsSettings.lightsUseLinearIntensity, temperature=GraphicsSettings.lightsUseColorTemperature;
        var hd=Pipeline();
        try
        {
            GraphicsSettings.defaultRenderPipeline=hd;
            for(int i=0;i<oldLevels.Length;i++) {QualitySettings.SetQualityLevel(i,false);QualitySettings.renderPipeline=hd;}
            QualitySettings.SetQualityLevel(level,false);
            // Unity 6000.3 / HDRP 17.3: the Wizard's global settings bootstrap is internal.
            var globals=typeof(HDRenderPipelineAsset).Assembly.GetType("UnityEngine.Rendering.HighDefinition.HDRenderPipelineGlobalSettings",true);
            var init=globals.GetMethod("Ensure",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public);
            if(init==null || init.Invoke(null,new object[]{true})==null) throw new BuildFailedException("HDRP globals unavailable");
            PlayerSettings.defaultIsNativeResolution=false;
            PlayerSettings.defaultScreenWidth=2560;PlayerSettings.defaultScreenHeight=1600;
            PlayerSettings.fullScreenMode=FullScreenMode.FullScreenWindow;
            PlayerSettings.productName="Level 0 - HDRP Study";
            if(!Environment.GetCommandLineArgs().Contains("-reuseHallBake"))
            {
                var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                Materials();Layout();Rig();BakeEndless();
                BakeRoom(scene);
            }
            BindRedRoom();
            Verify();
            if(Environment.GetCommandLineArgs().Contains("-depthBakeOnly"))return;
            var dest=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../Windows-HDRP/Level0.exe"));
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                target=BuildTarget.StandaloneWindows64,scenes=ReelBuild.Scenes(Room),locationPathName=dest,options=BuildOptions.None});
            Debug.Log($"L0HD Windows {report.summary.result} {dest} errors={report.summary.totalErrors} warnings={report.summary.totalWarnings}");
            if(report.summary.result!=BuildResult.Succeeded) throw new BuildFailedException("HDRP build failed");
        }
        finally
        {
            GraphicsSettings.defaultRenderPipeline=Reload(old);
            for(int i=0;i<oldLevels.Length;i++){QualitySettings.SetQualityLevel(i,false);QualitySettings.renderPipeline=Reload(oldLevels[i]);}
            QualitySettings.SetQualityLevel(level,false);
            QualitySettings.lodBias=originalLod;
            GraphicsSettings.lightsUseLinearIntensity=linear;GraphicsSettings.lightsUseColorTemperature=temperature;
            PlayerSettings.defaultIsNativeResolution=native;
            PlayerSettings.fullScreenMode=mode;
            PlayerSettings.defaultScreenWidth=width;PlayerSettings.defaultScreenHeight=height;
            PlayerSettings.productName=title;
            if(previous.Length>0 && previous.All(x=>!string.IsNullOrEmpty(x.path))) EditorSceneManager.RestoreSceneManagerSetup(previous);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            AssetDatabase.SaveAssets();
            if(AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline)!=old)
                throw new BuildFailedException("Default pipeline restore failed");
            for(int i=0;i<oldLevels.Length;i++)
                if(AssetDatabase.GetAssetPath(QualitySettings.GetRenderPipelineAssetAt(i))!=oldLevels[i])
                    throw new BuildFailedException("Quality override restore failed at "+i);
            Debug.Log("L0HD restored "+old+" and all quality overrides; original defaults: "+width+"x"+height);
        }
    }
}
