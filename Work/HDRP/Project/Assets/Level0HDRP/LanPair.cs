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
    const int Protocol=0x43440702;
    const byte Hello=1,Welcome=2,Ready=3,Role=4,Ping=5;
    public const byte Pose=10,World=11,Request=12,Receipt=13,Tin=14;
    public static bool Active{get;private set;}
    public static bool Host{get;private set;}
    public static bool Busy=>listener!=null||peer!=null;
    public static bool Here{get;private set;}
    public static bool Other{get;private set;}
    public static bool Owner=>Active&&Here&&authority==(Host?1:2);
    public static bool Linked=>Active&&Here&&Other&&authority!=0;
    public static string Notice="",Invite="";
    static byte authority;
    static int pin;
    static Socket listener,peer;
    static System.Threading.Tasks.Task dialing;
    static double since,lastRead,lastPing;
    const int Limit=4096;
    static readonly byte[] rx=new byte[65536],tx=new byte[65536];
    static int received,pending;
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
        try{peer?.Close();}catch(Exception){}
        try{listener?.Close();}catch(Exception){}
        listener=peer=null;dialing=null;Active=Here=Other=Host=false;
        authority=0;received=pending=pin=0;Invite="";Notice=message;
    }
    public static void Create(string address){
        Close();
        try{
            if(!IPAddress.TryParse(address,out var ip)||!Private(ip))throw new ArgumentException();
            listener=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            listener.ExclusiveAddressUse=true;
            listener.Bind(new IPEndPoint(ip,Port));listener.Listen(1);listener.Blocking=false;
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
            peer=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            since=lastRead=Now;Notice="正在连接房主…";
            dialing=peer.ConnectAsync(new IPEndPoint(ip,Port));
        }catch(Exception){Close("连接失败，请检查房主地址和虚拟局域网");}
    }
    static void Configure(){
        peer.NoDelay=true;peer.Blocking=false;since=lastRead=lastPing=Now;
    }
    public static BinaryWriter Begin(byte kind){
        frame.SetLength(0);writer.Write(kind);return writer;
    }
    public static void Commit(){
        int n=(int)frame.Length;
        if(!Busy||peer==null)return;
        if(n>Limit||pending+n+2>tx.Length){Close("网络积压，已退出联机");return;}
        tx[pending++]=(byte)n;tx[pending++]=(byte)(n>>8);
        Buffer.BlockCopy(frame.GetBuffer(),0,tx,pending,n);pending+=n;
    }
    static void Flush(){
        if(peer==null||pending==0||!peer.Poll(0,SelectMode.SelectWrite))return;
        int n=peer.Send(tx,0,pending,SocketFlags.None,out var err);
        if(err==SocketError.WouldBlock)return;
        if(err!=SocketError.Success||n<=0)throw new IOException();
        pending-=n;if(pending>0)Buffer.BlockCopy(tx,n,tx,0,pending);
    }
    static void Choose(){
        if(!Host||authority!=0||(!Here&&!Other))return;
        authority=(byte)(Here?1:2);
        Begin(Role).Write(authority);Commit();
    }
    public static void EnterDock(){
        if(!Active||Here)return;
        Here=true;Begin(Ready);Commit();Choose();
    }
    static void Dispatch(BinaryReader input,HdrpWalk player){
        byte kind=input.ReadByte();
        if(!Active){
            if(!((Host&&kind==Hello)||(!Host&&kind==Welcome)))throw new InvalidDataException();
            if(input.ReadInt32()!=Protocol)throw new NotSupportedException();
            if(Host&&input.ReadInt32()==pin){
                listener.Close();listener=null;Begin(Welcome).Write(Protocol);Commit();Active=true;
            }else if(!Host)Active=true;
            else throw new InvalidDataException();
            Notice="连接成功";Invite="";lastPing=Now;
        }else if(kind==Ready&&!Other){Other=true;Choose();}
        else if(kind==Role&&!Host&&authority==0){
            authority=input.ReadByte();if(authority!=1&&authority!=2)throw new InvalidDataException();
        }else if(kind!=Ping){
            if(!Linked||!player||kind<Pose||kind>Tin)throw new InvalidDataException();
            player.PairReceive(kind,input);
        }
        if(input.BaseStream.Position!=input.BaseStream.Length)throw new InvalidDataException();
    }
    public static void Tick(HdrpWalk player=null){
        if(!Busy)return;
        try{
            if(peer==null){
                if(!listener.Poll(0,SelectMode.SelectRead))return;
                peer=listener.Accept();
                if(!Private(((IPEndPoint)peer.RemoteEndPoint).Address))throw new IOException();
                Configure();
            }
            if(dialing!=null){
                if(Now-since>12){Close("连接超时，确认在同一虚拟网络并允许游戏通信");return;}
                if(!dialing.IsCompleted)return;
                dialing.GetAwaiter().GetResult();dialing=null;Configure();
                var w=Begin(Hello);w.Write(Protocol);w.Write(pin);Commit();
            }
            if(Now-lastRead>(Active?75:12))throw new IOException();
            if(Active&&Now-lastPing>2){lastPing=Now;Begin(Ping);Commit();}
            Flush();
            if(peer.Poll(0,SelectMode.SelectRead)&&received<rx.Length){
                int n=peer.Receive(rx,received,rx.Length-received,SocketFlags.None,out var err);
                if(err!=SocketError.WouldBlock){
                    if(err!=SocketError.Success||n==0)throw new IOException();
                    received+=n;
                }
            }
            int start=0;
            for(int k=0;k<64&&received-start>=2;k++){
                int size=rx[start]|(rx[start+1]<<8);
                if(size<1||size>Limit)throw new InvalidDataException();
                if(size+2>received-start)break;
                using(var reader=new BinaryReader(new MemoryStream(rx,start+2,size,false)))Dispatch(reader,player);
                if(!Busy)return;
                lastRead=Now;start+=size+2;
            }
            if(start>0){received-=start;Buffer.BlockCopy(rx,start,rx,0,received);}
            Flush();
        }catch(NotSupportedException){
            if(Host&&listener!=null){
                try{peer?.Close();}catch(Exception){}
                peer=null;received=pending=0;Notice="游戏版本不同，请双方更新至同一版后重试";
            }else Close("游戏版本不同，请双方更新至同一版后重试");
        }catch(Exception){
            if(Host&&!Active&&listener!=null){
                try{peer?.Close();}catch(Exception){}
                peer=null;received=pending=0;Notice="连接未通过，继续等待队友";
            }else Close(Active?"队友已离线，本次双人探索结束":"连接失败，请核对邀请地址、版本和虚拟网络");
        }
    }
}
