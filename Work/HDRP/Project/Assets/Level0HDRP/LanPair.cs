using System;
using System.IO;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using UnityEngine;

// Trusted LAN only. No external service, NAT traversal, discovery or firewall edits.
// No scene objects retained: each loaded scene pumps this one bounded connection.
internal static class LanPair {
    public const int Port=27761;
    const int Protocol=0x43440703;
    const byte Hello=1,Welcome=2,Ready=3,Role=4,Ping=5;
    public const byte Pose=10,World=11,Request=12,Receipt=13,Tin=14;
    public static bool Active{get;private set;}
    public static bool Host{get;private set;}
    public static bool Busy=>listener!=null||peer!=null;
    public static bool Here{get;private set;}
    public static bool Other{get;private set;}
    public static bool Owner=>Active&&Here&&authority==(Host?1:2);
    public static bool Linked=>Active&&!Recovering&&Here&&Other&&authority!=0;
    public static string Notice="",Invite="";
    static byte authority;
    static int pin;
    static Socket listener,peer;
    static System.Threading.Tasks.Task dialing;
    static double since,lastRead,lastPing;
    const int Limit=4096;
    static readonly byte[] rx=new byte[65536];
    static int received;
    static readonly MemoryStream frame=new MemoryStream(Limit);
    static readonly BinaryWriter writer=new BinaryWriter(frame);
    static double Now=>Time.realtimeSinceStartupAsDouble;
    static bool Private(IPAddress ip){
        if(ip==null||ip.AddressFamily!=AddressFamily.InterNetwork)return false;
        var b=ip.GetAddressBytes();
        return IPAddress.IsLoopback(ip)||b[0]==10||b[0]==26||
            b[0]==172&&b[1]>=16&&b[1]<32||b[0]==192&&b[1]==168||
            b[0]==100&&b[1]>=64&&b[1]<128;
    }
    public static List<string> Addresses(){
        var ips=new List<string>();
        void Add(IPAddress ip){
            if(!Private(ip)||IPAddress.IsLoopback(ip)||ips.Contains(ip.ToString()))return;
            if(ip.GetAddressBytes()[0]==26)ips.Insert(0,ip.ToString());else ips.Add(ip.ToString());
        }
        try{
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){
                if(n.OperationalStatus!=OperationalStatus.Up)continue;
                foreach(var addr in n.GetIPProperties().UnicastAddresses)Add(addr.Address);
            }
        }catch(Exception){}
        if(ips.Count==0)try{foreach(var ip in Dns.GetHostAddresses(Dns.GetHostName()))Add(ip);}catch(Exception){}
        ips.Add("127.0.0.1");return ips;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Init(){
        Close();Application.quitting-=Quit;Application.quitting+=Quit;
    }
    static void Quit(){Close();}
    public static void Close(string message=""){
        Drop();
        try{listener?.Close();}catch(Exception){}
        listener=peer=null;dialing=null;Active=Here=Other=Host=false;
        authority=0;received=pin=Epoch=Merged=0;seat=Guid.Empty;address=null;Recovering=false;expires=nextDial=0;RTT=Jitter=Up=Down=0;Invite="";Notice=message;
    }
    public static void Create(string address){
        Close();
        try{
            if(!IPAddress.TryParse(address,out var ip)||!Private(ip))throw new ArgumentException();
            LanPair.address=new IPEndPoint(ip,Port);Listen();
            using(var rng=System.Security.Cryptography.RandomNumberGenerator.Create()){
                var token=new byte[4];rng.GetBytes(token);pin=100000+(int)(BitConverter.ToUInt32(token,0)%900000);
            }
            Host=true;Invite=ip+"#"+pin;Notice="等待另一名探索者加入";
        }catch(Exception){Close("无法在此地址建房，请检查网卡或端口 27761");}
    }
    public static void Join(string code){
        Close();
        try{
            var a=code.Trim().Split('#');
            if(a.Length!=2||!IPAddress.TryParse(a[0],out var ip)||!Private(ip)||
                ip.ToString()!=a[0]||a[1].Length!=6||!int.TryParse(a[1],out pin)||pin<100000||pin>999999){
                Close("请粘贴房主提供的完整邀请地址（含 # 和六位数字）");return;
            }
            LanPair.address=new IPEndPoint(ip,Port);Notice="正在连接房主…";Dial();
        }catch(Exception){Close("连接失败，请检查房主地址和虚拟局域网");}
    }
    // The room outlives the socket. Keep identity, scene and simulation ownership
    // in memory only. A second user with an old invitation cannot take a seat.
    const byte Resume=6,Resumed=7,Bye=8,Echo=9;
    public const byte Actors=15,Pack=16;
    static bool sentHere;
    static Guid seat;
    static IPEndPoint address;
    static Wire wire;
    static double expires,nextDial,statsAt,previousRTT;
    static int retries,uploaded,downloaded,inMerged;
    public static int Epoch{get;private set;}
    public static bool Recovering{get;private set;}
    public static int Left=>Math.Max(0,(int)Math.Ceiling(expires-Now));
    public static float RTT{get;private set;}
    public static float Jitter{get;private set;}
    public static float Up{get;private set;}
    public static float Down{get;private set;}
    public static int Merged{get;private set;}
    public static string Summary=>(Host?"HOST":"GUEST")+"  "+(Recovering?"RETRY":RTT<=0?"...":RTT>180||Jitter>55?"UNSTABLE":"OK")+
        "\nRTT "+RTT.ToString("0")+" ms   JIT "+Jitter.ToString("0")+" ms\nUP "+Up.ToString("0.0")+"   DN "+Down.ToString("0.0")+" KB/s\nMERGED "+Merged+"   REJOIN "+Epoch;
    // One IO thread per socket. No scene, Transform, Unity time or callbacks on it.
    // Fixed buffers, no per-packet allocation. A reliable command is a barrier:
    // its pose and the last complete frame in flight can never be overwritten.
    sealed class Wire {
        readonly Socket socket;
        readonly object gate=new object();
        readonly byte[] incoming=new byte[65536],waiting=new byte[65536];
        readonly byte[] send=new byte[16384],read=new byte[16384];
        int length,queue,pose=-1,actor=-1;
        public int sent,got,merged;
        public volatile bool fault;
        volatile bool stopping;
        public Wire(Socket s){
            socket=s;
            new System.Threading.Thread(Pump){IsBackground=true,Name="Crossdock link"}.Start();
        }
        public void Stop(){stopping=true;try{socket.Close();}catch(Exception){}}
        public void Add(byte[] packet,int n){
            lock(gate){
                int slot=packet[0]==Pose?pose:packet[0]==Actors?actor:-1;
                if(slot>=0&&n==(waiting[slot]|waiting[slot+1]<<8)){
                    Buffer.BlockCopy(packet,0,waiting,slot+2,n);merged++;return;
                }
                if(n<1||n>Limit||queue+2+n>waiting.Length){fault=true;return;}
                if(packet[0]==Pose)pose=queue;
                else if(packet[0]==Actors)actor=queue;
                else pose=actor=-1;
                waiting[queue++]=(byte)n;waiting[queue++]=(byte)(n>>8);
                Buffer.BlockCopy(packet,0,waiting,queue,n);queue+=n;
            }
        }
        public int Drain(byte[] bytes,int offset){
            lock(gate){
                int count=Math.Min(length,bytes.Length-offset);
                if(count>0){
                    Buffer.BlockCopy(incoming,0,bytes,offset,count);
                    length-=count;
                    if(length!=0)Buffer.BlockCopy(incoming,count,incoming,0,length);
                }
                return count;
            }
        }
        void Pump(){
            int pos=0,end=0;
            try{
                while(!stopping&&!fault){
                    if(pos==end)lock(gate){
                        pos=0;end=Math.Min(queue,send.Length);
                        if(end!=0){
                            Buffer.BlockCopy(waiting,0,send,0,end);queue-=end;
                            if(queue>0)Buffer.BlockCopy(waiting,end,waiting,0,queue);
                            pose=actor=-1;
                        }
                    }
                    if(pos<end&&socket.Poll(0,SelectMode.SelectWrite)){
                        int n=socket.Send(send,pos,end-pos,SocketFlags.None,out var err);
                        if(err!=SocketError.WouldBlock){
                            if(err!=SocketError.Success||n<=0)break;
                            pos+=n;System.Threading.Interlocked.Add(ref sent,n);
                        }
                    }
                    if(!socket.Poll(2500,SelectMode.SelectRead))continue;
                    int size=socket.Receive(read,0,read.Length,SocketFlags.None,out var state);
                    if(state==SocketError.WouldBlock)continue;
                    if(state!=SocketError.Success||size<=0)break;
                    lock(gate){
                        if(length+size>incoming.Length)break;
                        Buffer.BlockCopy(read,0,incoming,length,size);length+=size;
                    }
                    System.Threading.Interlocked.Add(ref got,size);
                }
            }catch(Exception){}finally{fault=true;}
        }
        public void Leave(){
            // A deliberate departure is not a link failure. Hand the remaining
            // ordered data to this worker, and close only after its final frame.
            Add(new byte[]{Bye},1);
            var live=this;
            System.Threading.ThreadPool.QueueUserWorkItem(_=>{
                for(int i=0;i<25&&!live.fault;i++)System.Threading.Thread.Sleep(10);
                live.Stop();
            });
        }
    }
    static readonly MemoryStream incomingStream=new MemoryStream(Limit);
    static readonly BinaryReader decoder=new BinaryReader(incomingStream);
    static void Drop(){
        if(wire!=null)wire.Stop();
        else try{peer?.Close();}catch(Exception){}
        wire=null;peer=null;dialing=null;received=0;
    }
    public static void Leave(){
        if(wire!=null&&Active&&!Recovering){wire.Leave();wire=null;peer=null;}
    }
    static void Listen(){
        var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
        try{socket.ExclusiveAddressUse=true;socket.Bind(address);socket.Listen(1);socket.Blocking=false;listener=socket;}
        catch{socket.Close();throw;}
    }
    static void Dial(){
        peer=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
        since=lastRead=Now;dialing=peer.ConnectAsync(address);
    }
    static void Retry(){
        Drop();
        if(!Recovering){expires=Now+300;retries=0;Recovering=true;}
        nextDial=Now+(Host?0:Math.Min(4,.45*(++retries)));
        Notice="联机中断，保留当前位置";
    }
    public static void RetryNow(){if(!Recovering)return;if(!Host&&dialing!=null)Drop();nextDial=0;}
    static void Admit(){
        if(Recovering)Epoch++;
        Recovering=false;expires=0;Active=true;Invite="";Notice="连接成功";
        lastRead=Now;lastPing=Now-1;pin=0;
    }
    static void Configure(){
        peer.NoDelay=true;peer.Blocking=false;
        since=lastRead=lastPing=statsAt=Now;
        previousRTT=0;uploaded=downloaded=inMerged=0;RTT=Jitter=Up=Down=0;
        wire=new Wire(peer);
    }
    public static BinaryWriter Begin(byte kind){
        frame.SetLength(0);writer.Write(kind);return writer;
    }
    public static void Commit(){
        if(wire==null)return;
        int n=(int)frame.Length;
        if(Recovering&&frame.GetBuffer()[0]!=Resume&&frame.GetBuffer()[0]!=Resumed)return;
        wire.Add(frame.GetBuffer(),n);
    }
    static void Choose(){
        if(!Host||authority!=0||(!Here&&!Other))return;
        authority=(byte)(Here?1:2);
        Begin(Role).Write(authority);Commit();
    }
    public static void EnterDock(){
        if(!Active||Here)return;
        Here=true;
        if(!Recovering){Begin(Ready);Commit();Choose();}
    }
    static void Dispatch(BinaryReader input,HdrpWalk player){
        byte kind=input.ReadByte();
        if(Recovering){
            if(kind!=(Host?Resume:Resumed)||input.ReadInt32()!=Protocol||new Guid(input.ReadBytes(16))!=seat)
                throw new InvalidDataException();
            bool remote=input.ReadBoolean();
            if(Other&&!remote)throw new InvalidDataException();
            Other=remote;
            if(Host){
                if(authority==0&&(Here||Other))authority=(byte)(Here?1:2);
                var w=Begin(Resumed);w.Write(Protocol);w.Write(seat.ToByteArray());w.Write(Here);w.Write(authority);Commit();
            }else{
                byte role=input.ReadByte();
                if(role>2||authority!=0&&role!=authority)throw new InvalidDataException();
                authority=role;
            }
            Admit();
            if(!Host&&Here&&!sentHere){Begin(Ready);Commit();}
        }else if(!Active){
            if(!((Host&&kind==Hello)||(!Host&&kind==Welcome)))throw new InvalidDataException();
            if(input.ReadInt32()!=Protocol)throw new NotSupportedException();
            if(Host){
                if(input.ReadInt32()!=pin)throw new InvalidDataException();
                seat=Guid.NewGuid();
                var w=Begin(Welcome);w.Write(Protocol);w.Write(seat.ToByteArray());Commit();
            }else seat=new Guid(input.ReadBytes(16));
            Admit();
        }else if(kind==Bye){Close("队友已离开双人房间");}
        else if(kind==Ready&&!Other){Other=true;Choose();}
        else if(kind==Role&&!Host&&authority==0){
            authority=input.ReadByte();if(authority!=1&&authority!=2)throw new InvalidDataException();
        }else if(kind==Ping){Begin(Echo).Write(input.ReadDouble());Commit();}
        else if(kind==Echo){
            double delay=(Now-input.ReadDouble())*1000;
            if(!(delay>=0&&delay<120000))return;
            if(previousRTT!=0)Jitter+=(float)((Math.Abs(delay-previousRTT)-Jitter)*.25);
            previousRTT=delay;RTT=RTT==0?(float)delay:RTT+((float)delay-RTT)*.25f;
        }else{
            if(!Linked||!player||kind<Pose||kind>Pack)throw new InvalidDataException();
            player.PairReceive(kind,input);
        }
    }
    static bool IsSuperseded(int at,int n){
        byte kind=rx[at+2];if(kind!=Pose&&kind!=Actors)return false;
        // Bounded lookahead so floods cannot turn a render frame quadratic.
        int limit=Math.Min(received,at+16384);
        for(int i=at+n+2;i+3<=limit;){
            int length=rx[i]|rx[i+1]<<8;
            if(length<1||length>Limit||i+2+length>limit)return false;
            byte next=rx[i+2];
            if(next==kind)return true;
            if(next!=Pose&&next!=Actors)return false;
            i+=length+2;
        }
        return false;
    }
    public static void Tick(HdrpWalk player=null){
        if(!Busy&&!Recovering)return;
        try{
            if(Recovering){
                if(Now>=expires){Close("五分钟内未能恢复连接，本次探索已结束");return;}
                if(peer==null){
                    if(Now<nextDial)return;
                    if(!Host)Dial();else if(listener==null)Listen();
                }
            }
            if(peer==null){
                if(!listener.Poll(0,SelectMode.SelectRead))return;
                peer=listener.Accept();
                if(!Private(((IPEndPoint)peer.RemoteEndPoint).Address))throw new IOException();
                Configure();
            }
            if(dialing!=null){
                if(Now-since>(Recovering?3:12))throw new IOException();
                if(!dialing.IsCompleted)return;
                dialing.GetAwaiter().GetResult();dialing=null;Configure();
                if(Recovering){
                    var w=Begin(Resume);w.Write(Protocol);w.Write(seat.ToByteArray());w.Write(sentHere=Here);Commit();
                }else{
                    var w=Begin(Hello);w.Write(Protocol);w.Write(pin);Commit();
                }
            }
            if(wire==null)return;
            received+=wire.Drain(rx,received);
            int start=0;
            for(int k=0;k<32&&received-start>=2;k++){
                int size=rx[start]|(rx[start+1]<<8);
                if(size<1||size>Limit)throw new InvalidDataException();
                if(size+2>received-start)break;
                if(Active&&!Recovering&&IsSuperseded(start,size)){
                    inMerged++;start+=size+2;continue;
                }
                incomingStream.SetLength(0);incomingStream.Write(rx,start+2,size);incomingStream.Position=0;
                bool resuming=Recovering;
                Dispatch(decoder,player);
                if(wire==null)return;
                if(incomingStream.Position!=size)throw new InvalidDataException();
                lastRead=Now;start+=size+2;
                if(resuming)break;
            }
            if(start>0){received-=start;if(received>0)Buffer.BlockCopy(rx,start,rx,0,received);}
            if(wire.fault&&(received<2||received<2+(rx[0]|rx[1]<<8))||Now-lastRead>(Recovering?4:!Active?12:Linked?8:25))throw new IOException();
            if(!Active||Recovering)return;
            if(Now-lastPing>=1){lastPing=Now;Begin(Ping).Write(Now);Commit();}
            if(Now-statsAt>=1){
                int tx=System.Threading.Volatile.Read(ref wire.sent),read=System.Threading.Volatile.Read(ref wire.got);
                float scale=(float)(1/(1024*(Now-statsAt)));
                Up=(tx-uploaded)*scale;Down=(read-downloaded)*scale;
                Merged=inMerged+System.Threading.Volatile.Read(ref wire.merged);
                uploaded=tx;downloaded=read;statsAt=Now;
            }
        }catch(InvalidDataException) when (Active&&!Recovering){
            Close("联机数据异常，双方请核对测试版");
        }catch(NotSupportedException){
            if(Host&&!Active&&listener!=null){Drop();Notice="游戏版本不同，请双方更新至同一版后重试";}
            else Close("游戏版本不同，请双方更新至同一版后重试");
        }catch(Exception){
            if(Active)Retry();
            else if(Host&&listener!=null){Drop();Notice="连接未通过，继续等待队友";}
            else Close("连接失败，请核对邀请地址、版本和虚拟网络");
        }
    }
}
