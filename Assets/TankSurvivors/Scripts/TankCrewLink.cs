using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;
namespace TankSurvivors {
 // One authoritative host and one support station. Messages are bounded datagrams.
 internal static class TankCrewLink {
    const int Port=47207;
    static UdpClient socket;
    static IPEndPoint peer;
    static string token;
    static float sent,lastHeard;
    internal static bool Host, Fire, Repair;
    internal static bool Active=>socket!=null;
    internal static bool Connected=>Active && peer!=null && Time.realtimeSinceStartup-lastHeard<6;
    internal static float Aim;
    internal static string Error="";
    internal static Frame View;
    [Serializable] internal class Frame { public string id; public float x,z; public float[] dx,dz; public int hp,gun,wave,prize;public bool down,done; }
    internal static bool Open(bool host,string ip){
        Close();Error="";
        try{Host=host;socket=host?new UdpClient(Port):new UdpClient(0);socket.Client.Blocking=false;
            token=host?Guid.NewGuid().ToString("N"):"";if(!host)peer=new IPEndPoint(IPAddress.Parse(ip),Port);
            lastHeard=-100;sent=-10;return true;
        }catch(Exception ex){Error=ex.Message;Close();return false;}
    }
    internal static void Close(){socket?.Close();socket=null;peer=null;View=null;Fire=Repair=false;}
    static void Send(string msg){if(peer==null || socket==null)return;var bytes=Encoding.UTF8.GetBytes(msg);socket.Send(bytes,bytes.Length,peer);}
    internal static void Poll(Frame frame=null){
        if(!Active)return;
        try{
            float now=Time.realtimeSinceStartup;
            for(int i=0;i<32 && socket.Available>0;i++){
                IPEndPoint from=null;var bytes=socket.Receive(ref from);if(bytes.Length>8192)continue;
                string message=Encoding.UTF8.GetString(bytes);
                if(Host && message=="TC5 HELLO" && (peer==null || from.Equals(peer) || now-lastHeard>6)){peer=from;lastHeard=now;Send("OK "+token);continue;}
                if(peer==null || !peer.Equals(from))continue;
                if(!Host && message.StartsWith("OK ") && message.Length==35){token=message.Substring(3);lastHeard=now;continue;}
                if(string.IsNullOrEmpty(token)||!message.StartsWith(token+" "))continue;
                string body=message.Substring(33);
                if(Host){var s=body.Split(',');if(s.Length!=3 || !int.TryParse(s[0],out int degrees)||degrees < -180 ||degrees>180)continue;
                    Aim=degrees;Fire=s[1]=="1";Repair=s[2]=="1";}
                else{var v=JsonUtility.FromJson<Frame>(body);if(v==null||v.dx==null||v.dz==null||v.dx.Length!=v.dz.Length||v.dx.Length>80)continue;
                    View=v;if(v.done && v.prize>0 && TankEndgame.Get("crew."+token)==0){TankEndgame.Put("crew."+token,1);TankMeta.Award(v.prize);PlayerPrefs.Save();}}
                lastHeard=now;
            }
            if(now-sent<.10f)return;sent=now;
            if(Host){if(frame!=null && peer!=null)Send(token+" "+JsonUtility.ToJson(frame));}
            else if(!Connected || string.IsNullOrEmpty(token))Send("TC5 HELLO");
            else Send(token+" "+Mathf.RoundToInt(Aim)+","+(Fire?"1":"0")+","+(Repair?"1":"0"));
            if(Host && !Connected)Fire=Repair=false;
        }catch(SocketException ex){Error=ex.SocketErrorCode.ToString();}catch(ArgumentException){Error="Invalid crew packet";}
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Init(){Close();Application.quitting-=Close;Application.quitting+=Close;}
 }
}