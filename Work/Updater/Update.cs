// Crossdock Win64. No elevated permissions, external commands or installer.
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;

internal static class Update {
    const string Origin="https://github.com/yxu9949-design/Level1-Crossdock/releases/";
    const string Channel="latest/download/update.dat";
    const string Catalog="update.dat", State=".crossdock", Pending=".crossdock/pending", Previous=".crossdock/previous";
    const int Block=262144;
    const int Minimum=201;
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')+"\\";
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=16777216};
    static readonly Regex Digest=new Regex("^[a-f0-9]{64}$");
    static readonly Regex Tag=new Regex(@"^v[0-9]+\.[0-9]+\.[0-9]+$");
    static long received;
    static bool auto,check;
    public class Part {public string tag{get;set;} public string name{get;set;} public int size{get;set;} public string sha{get;set;}}
    public class Entry {public string name{get;set;} public int size{get;set;} public string sha{get;set;} public string[] pieces{get;set;} public long offset{get;set;} public int compressed{get;set;}}
    public class Index {
        public int build{get;set;} public string tag{get;set;} public string product{get;set;} public int block{get;set;}
        public List<Entry> files{get;set;} public Dictionary<string,Part> locations{get;set;} public Dictionary<string,string> obsolete{get;set;}
    }
    public class Change {public string path{get;set;} public string before{get;set;} public string after{get;set;}}
    static void Must(bool good,string reason){if(!good)throw new IOException(reason);}
    static string Hex(byte[] a){return BitConverter.ToString(a).Replace("-","").ToLowerInvariant();}
    static string Hash(byte[] b){using(var h=SHA256.Create())return Hex(h.ComputeHash(b));}
    static string Sum(string file){if(!File.Exists(file))return null;using(var h=SHA256.Create())using(var f=File.OpenRead(file))return Hex(h.ComputeHash(f));}
    static bool Managed(string n){return n.StartsWith("Windows-HDRP/",StringComparison.Ordinal)||n.StartsWith("实体模型/",StringComparison.Ordinal);}
    static string Local(string path){
        Must(!String.IsNullOrWhiteSpace(path)&&!Path.IsPathRooted(path)&&!path.Contains("\\"),"无效相对路径");
        string full=Root;
        foreach(var s in path.Split('/')){
            Must(s.Length>0&&s.TrimEnd(' ','.')==s&&s.IndexOfAny(Path.GetInvalidFileNameChars())<0&&!Regex.IsMatch(s,@"^(CON|PRN|NUL|AUX|COM[0-9]|LPT[0-9])(\.|$)",RegexOptions.IgnoreCase),"不安全的文件名");
            full=Path.Combine(full,s);
            try{Must((File.GetAttributes(full)&FileAttributes.ReparsePoint)==0,"不允许链接目录："+s);}
            catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
        Must(Path.GetFullPath(full).StartsWith(Root,StringComparison.OrdinalIgnoreCase),"路径超出游戏目录");
        return full;
    }
    static string Prepare(string path){var f=Local(path);Directory.CreateDirectory(Path.GetDirectoryName(f));return f;}
    static string Size(long n){return n>=1048576?(n/1048576.0).ToString("F2")+" MiB":n>=1024?(n/1024.0).ToString("F1")+" KiB":n+" B";}
    static Index Read(byte[] raw){
        Must(raw.Length>384&&raw.Length<=16777216,"版本清单长度错误");
        using(var sr=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("public.xml")))
        using(var rsa=new RSACryptoServiceProvider(new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey})){
            rsa.PersistKeyInCsp=false;rsa.FromXmlString(sr.ReadToEnd());
            using(var sha=SHA256.Create()){
                var sig=new byte[384];Buffer.BlockCopy(raw,0,sig,0,384);
                Must(rsa.VerifyHash(sha.ComputeHash(raw,384,raw.Length-384),CryptoConfig.MapNameToOID("SHA256"),sig),"签名验证失败，拒绝安装。");
            }
        }
        var idx=Json.Deserialize<Index>(Encoding.UTF8.GetString(raw,384,raw.Length-384));
        Must(idx.product=="Crossdock-1497699263-win64-v1"&&idx.block==Block&&idx.build>=Minimum&&Tag.IsMatch(idx.tag),"不兼容的发行版");
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var e in idx.files){
            Must(Managed(e.name)&&paths.Add(Local(e.name))&&e.size>=0&&e.compressed>0&&e.offset>=0&&e.pieces.LongLength==(e.size+Block-1L)/Block&&e.pieces.All(p=>Digest.IsMatch(p))&&Digest.IsMatch(e.sha),"文件列表不合法");
        }
        Must(paths.Contains(Local("Windows-HDRP/Level0.exe"))&&paths.Contains(Local("Windows-HDRP/UnityPlayer.dll")),"游戏清单不完整");
        foreach(var kv in idx.obsolete)Must(Managed(kv.Key)&&paths.Add(Local(kv.Key))&&Digest.IsMatch(kv.Value),"无效旧文件");
        foreach(var x in idx.locations.Values)Must(Tag.IsMatch(x.tag)&&Regex.IsMatch(x.name,@"^blocks-[0-9]{4}\.dat$")&&x.size>0&&x.size<10000000&&Digest.IsMatch(x.sha),"数据包信息错误");
        return idx;
    }
    static byte[] Grab(string key,int limit,long offset){
        // Only release assets are requested. Never consume a full zip on a range miss.
        for(int attempt=0;;attempt++)try{
            using(var output=new MemoryStream()){
#if FIXTURE
                var file=Environment.GetEnvironmentVariable("CROSSDOCK_FIXTURE");
                using(var src=File.OpenRead(Path.Combine(file,key.Substring(key.LastIndexOf('/')+1)))){
                    if(offset>=0)src.Position=offset;
                    Transfer(src,output,limit,offset>=0);
                }
#else
                var uri=new Uri(Origin+key);
                for(int redir=0;;redir++){
                    string host=uri.DnsSafeHost;
                    Must(redir<6&&uri.Scheme=="https"&&uri.IsDefaultPort&&(host=="github.com"||host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)||host=="objects-origin.githubusercontent.com"),"非官方更新地址");
                    var req=(HttpWebRequest)WebRequest.Create(uri);
                    req.AllowAutoRedirect=false;req.Timeout=25000;req.ReadWriteTimeout=30000;
                    req.UserAgent="Level1-Crossdock-Windows/1.0";req.KeepAlive=false;
                    if(offset>=0)req.AddRange(offset,offset+limit-1);
                    using(var resp=(HttpWebResponse)req.GetResponse()){
                        int code=(int)resp.StatusCode;
                        if(code==301||code==302||code==303||code==307||code==308){uri=new Uri(uri,resp.Headers["Location"]);continue;}
                        if(offset>=0)Must(code==206&&(resp.Headers["Content-Range"]??"").StartsWith("bytes "+offset+"-"+(offset+limit-1)+"/"),"网络不支持分段请求，已停止，不会改下整个游戏。");
                        else Must(code==200,"下载响应无效");
                        Must(resp.ContentLength<=limit,"下载超过允许大小");
                        using(var src=resp.GetResponseStream())Transfer(src,output,limit,offset>=0);
                        if(resp.ContentLength>=0)Must(output.Length==resp.ContentLength,"下载中断");
                        break;
                    }
                }
#endif
                received+=output.Length;return output.ToArray();
            }
        }catch(WebException err){
            if(err.Response!=null)err.Response.Dispose();
            if(attempt==2)throw new IOException("连接 GitHub 失败，请检查网络后重试。"+err.Status);
            Thread.Sleep(1100*(attempt+1));
        }
    }
    static void Transfer(Stream src,Stream dst,int max,bool exact){
        byte[] buf=new byte[65536];int n,total=0;
        while(total<max&&(n=src.Read(buf,0,Math.Min(max-total,buf.Length)))>0){dst.Write(buf,0,n);total+=n;}
        Must(exact?total==max:(total<max||src.ReadByte()==-1),"数据包大小异常");
    }
    static void Idle(){
        foreach(var p in Process.GetProcessesByName("Level0"))using(p){
            if(!p.HasExited)throw new IOException("请先退出游戏，再运行更新器。");
        }
    }
    static void CopyBlock(Stream input,Stream output,int count,string expected){
        var b=new byte[count];int pos=0;
        while(pos<count){int n=input.Read(b,pos,count-pos);Must(n>0,"数据块不完整");pos+=n;}
        Must(Hash(b)==expected,"分块校验失败");output.Write(b,0,count);
    }
    static Dictionary<string,long> LocalPieces(string file,Entry e){
        var map=new Dictionary<string,long>();
        if(!File.Exists(file))return map;
        using(var f=File.OpenRead(file))using(var reader=new BinaryReader(f)){
            while(f.Position<f.Length){long pos=f.Position;map[Hash(reader.ReadBytes(Block))]=pos;}
        }
        return map;
    }
    static byte[] Pack(Part p){
        string file=Local(State+"/cache/"+p.sha);
        if(Sum(file)==p.sha)return File.ReadAllBytes(file);
        Console.WriteLine("下载增量包 {0} / {1}  {2}",p.tag,p.name,Size(p.size));
        byte[] data=Grab("download/"+p.tag+"/"+p.name,p.size,-1);
        Must(data.Length==p.size&&Hash(data)==p.sha,"更新包损坏，拒绝安装。");
        File.WriteAllBytes(Prepare(State+"/cache/"+p.sha),data);return data;
    }
    static void Extract(Part p,HashSet<string> wanted,string txn){
        using(var stream=new GZipStream(new MemoryStream(Pack(p)),CompressionMode.Decompress))
        using(var r=new BinaryReader(stream)){
            long total=0;
            while(true){
                var id=r.ReadBytes(32);if(id.Length==0)break;
                string h=Hex(id);int len=r.ReadInt32();total+=len;
                Must(id.Length==32&&len>0&&len<=Block&&total<=8388608,"增量包格式异常");
                var data=r.ReadBytes(len);Must(data.Length==len&&Hash(data)==h,"增量块摘要不匹配");
                if(wanted.Remove(h))File.WriteAllBytes(Prepare(txn+"/pieces/"+h),data);
            }
        }
    }
    static void Rebuild(Index idx,Entry e,Dictionary<string,long> sources,string txn){
        string output=Prepare(txn+"/new/"+e.name);
        using(var dst=File.Create(output)){
            if(sources==null){
                Console.WriteLine("分段修复：{0}  {1}",e.name,Size(e.compressed));
                byte[] member=Grab("download/"+idx.tag+"/Crossdock-Win64.zip",e.compressed,e.offset);
                using(var deflate=new DeflateStream(new MemoryStream(member),CompressionMode.Decompress))
                    Transfer(deflate,dst,e.size,true);
            }else{
                string file=Local(e.name);
                using(var old=File.Exists(file)?File.OpenRead(file):null){
                    foreach(var h in e.pieces){
                        int n=(int)Math.Min(Block,e.size-dst.Position);long pos;
                        if(sources.TryGetValue(h,out pos)){old.Position=pos;CopyBlock(old,dst,n,h);}
                        else using(var input=File.OpenRead(Local(txn+"/pieces/"+h)))CopyBlock(input,dst,n,h);
                    }
                }
            }
        }
        Must(Sum(output)==e.sha,"文件校验不符："+e.name);
    }
    static void Switch(string src,string dst){
        if(src==null){if(File.Exists(dst))File.Delete(dst);}
        else if(File.Exists(dst))File.Replace(src,dst,null);
        else File.Move(src,dst);
    }
    static string Temp(){return State+"/job-"+Guid.NewGuid().ToString("N");}
    static List<Change> Plan(string dir){
        var plan=Json.Deserialize<List<Change>>(File.ReadAllText(Local(dir+"/plan.json")));
        foreach(var x in plan){
            Must((Managed(x.path)||x.path==Catalog)&&(x.before==null||Digest.IsMatch(x.before))&&(x.after==null||Digest.IsMatch(x.after)),"备份清单出错");
            string current=Sum(Local(x.path));
            Must(current==x.after||current==x.before,"文件已另外修改，停止还原："+x.path);
            if(x.before!=null)Must(Sum(Local(dir+"/old/"+x.path))==x.before,"备份损坏："+x.path);
        }
        return plan;
    }
    static void Restore(){
        Idle();var plan=Plan(Pending);
        foreach(var x in Enumerable.Reverse(plan)){
            string file=Local(x.path);if(Sum(file)==x.before)continue;
            string temp=null;
            if(x.before!=null){temp=Prepare(Pending+"/undo/"+x.path);File.Copy(Local(Pending+"/old/"+x.path),temp,true);}
            Switch(temp,file);Must(Sum(file)==x.before,"恢复失败："+x.path);
        }
        Directory.Move(Local(Pending),Local(Temp()+"-reverted"));
        Console.WriteLine("已恢复更新前的文件。");
    }
    static void Install(string txn,List<Change> changes){
        Idle();
        foreach(var x in changes){
            string original=Local(x.path);
            Must(Sum(original)==x.before,"游戏文件正在被占用或发生变动："+x.path);
            if(x.before!=null){
                var backup=Prepare(txn+"/old/"+x.path);
                File.Copy(original,backup);Must(Sum(backup)==x.before,"备份校验失败");
            }
        }
        File.WriteAllText(Prepare(txn+"/plan.json"),Json.Serialize(changes));
        Directory.Move(Local(txn),Local(Pending));
        try{
            int i=0;
            foreach(var x in changes){
                var dest=Prepare(x.path);
                Must(Sum(dest)==x.before,"安装时文件发生变化");
                Switch(x.after==null?null:Local(Pending+"/new/"+x.path),dest);
                Must(Sum(dest)==x.after,"安装后校验失败："+x.path);
#if FIXTURE
                if(++i==1&&Environment.GetEnvironmentVariable("CROSSDOCK_FAIL")=="1")throw new IOException("模拟写入中断");
#else
                ++i;
#endif
            }
            if(Directory.Exists(Local(Previous)))Directory.Move(Local(Previous),Local(Temp()+"-archive"));
            Directory.Move(Local(Pending),Local(Previous));
        }catch{Restore();throw;}
    }
    static int Run(string[] args){
        auto=args.Contains("--apply");check=args.Contains("--check");
        bool rollback=args.Contains("--rollback");
        Must(args.Length==0||(args.Length==1&&(auto||check||rollback)),"参数：--check / --apply / --rollback");
        Console.WriteLine("后室  /  夜班回声    ·    游戏更新");
        Must(File.Exists(Local("Windows-HDRP/Level0.exe"))||Directory.Exists(Local(Pending)),"请将更新器放在 Windows-HDRP 与 实体模型 两个文件夹旁边。");
        if(!check)Idle();
        using(var locked=new FileStream(Prepare(State+"/lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            if(Directory.Exists(Local(Pending))){
                Must(!check,"存在中断的更新，请直接运行更新器恢复。");
                Restore();Console.WriteLine("请重新运行更新器。");return 0;
            }
            if(rollback){
                Must(Directory.Exists(Local(Previous)),"未找到可恢复的更新。");
                Plan(Previous);Directory.Move(Local(Previous),Local(Pending));Restore();return 0;
            }
            string catalog=Local(Catalog);string oldHash=Sum(catalog);
            Index previous=oldHash==null?null:Read(File.ReadAllBytes(catalog));
            Console.WriteLine("正在连接 GitHub，检查签名和游戏文件…");
            var raw=Grab(Channel,16777216,-1);var idx=Read(raw);
            Must(previous==null||idx.build>previous.build||(idx.build==previous.build&&Hash(raw)==oldHash),"拒绝旧版或同编号的不同版本。");
            var files=new List<Entry>();var changes=new List<Change>();
            var maps=new Dictionary<string,Dictionary<string,long>>();
            var packs=new Dictionary<string,Part>();
            var need=new HashSet<string>();long bytes=0,space=0;
            foreach(var e in idx.files){
                string f=Local(e.name);var orig=Sum(f);
                if(orig==e.sha)continue;
                var map=LocalPieces(f,e);
                if(e.pieces.Any(h=>!map.ContainsKey(h)&&!idx.locations.ContainsKey(h))){
                    map=null;bytes+=e.compressed;
                }else foreach(var h in e.pieces){
                    if(map.ContainsKey(h)||!need.Add(h))continue;
                    var p=idx.locations[h];if(packs.ContainsKey(p.sha))continue;
                    packs.Add(p.sha,p);
                    if(Sum(Local(State+"/cache/"+p.sha))!=p.sha)bytes+=p.size;
                }
                space+=e.size+(orig==null?0L:new FileInfo(f).Length);
                files.Add(e);maps[e.name]=map;changes.Add(new Change{path=e.name,before=orig,after=e.sha});
            }
            foreach(var ob in idx.obsolete){
                var f=Local(ob.Key);
                if(Sum(f)==ob.Value){changes.Add(new Change{path=ob.Key,before=ob.Value});space+=new FileInfo(f).Length;}
            }
            string version=previous==null?"旧版（无清单）":previous.tag;
            Console.WriteLine("{0} → {1}   变化 {2} 个文件   需要下载 {3}",version,idx.tag,changes.Count,Size(bytes));
            if(oldHash!=Hash(raw))changes.Add(new Change{path=Catalog,before=oldHash,after=Hash(raw)});
            if(changes.Count==0){Console.WriteLine("已是最新版，文件校验通过。");return 0;}
            if(check)return 10;
            Must(new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace>space+bytes+(long)need.Count*Block+33554432,"磁盘可用空间不足。");
            if(!auto){
                Console.Write("按回车确认更新，输入 N 取消：");
                string reply=Console.ReadLine();if(reply==null||reply.Trim().Length!=0)return 0;
            }
            string txn=Temp();
            foreach(var p in packs.Values)Extract(p,need,txn);
            Must(need.Count==0,"缺少更新块。");
            foreach(var e in files)Rebuild(idx,e,maps[e.name],txn);
            if(oldHash!=Hash(raw))File.WriteAllBytes(Prepare(txn+"/new/"+Catalog),raw);
            Install(txn,changes);
            Console.WriteLine("已更新到 "+idx.tag+"。请运行 Windows-HDRP\\Level0.exe。");
            return 0;
        }
    }
    public static int Main(string[] args){
        Console.OutputEncoding=Encoding.UTF8;
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        try{return Run(args);}
        catch(Exception ex){Console.Error.WriteLine("未完成："+ex.Message);return 1;}
        finally{
            Console.WriteLine("本次接收 "+received+" 字节（含清单）");
            if(args.Length==0){Console.WriteLine("按回车关闭窗口。");Console.ReadLine();}
        }
    }
}
