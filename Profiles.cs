using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Serialization;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Windows.Forms;
using System.Drawing;

namespace FluentDesk {
public class Profile {
    public string Host="", User="", Resolution="保持布局", Monitors="", Topology="";
    public int Port=3389, Scale=0, Display=0, Sound=0;
    public bool DynamicOptIn=false, RemoteKeys=true;
    public bool Clipboard=true, Microphone=false, Full=false, SystemClient=false, Fast=true;
    public int Picture=-1;
    public static readonly string[] Modes={"自动","高清优先","均衡","流畅优先"};
    [XmlIgnore] public int Quality {
        get{return Picture>=0&&Picture<Modes.Length?Picture:Fast?0:3;}
        set{Picture=value>=0&&value<Modes.Length?value:0;Fast=Picture!=3;}
    }
    public int ColorBits{get{return Quality==3?16:32;}}
    public bool Adaptive{get{return Quality==0||Quality==1;}}
    public int ConnectionType{get{return Adaptive?7:Quality==2?4:1;}}
    public int Effects{get{return Quality==1?0x180:Quality==2?0x87:Quality==3?0x0f:0;}}
    public string Address { get { return Host.Contains(":") ? "["+Host+"]" : Host; } }
    public string Endpoint { get { return Address+(Port==3389?"":":"+Port); } }
    public override string ToString(){return Endpoint;}
    public Profile Copy(){return (Profile)MemberwiseClone();}
    public static bool Multi(int mode,int count,int screens){return screens>1&&(mode==1||(mode==2&&count>1));}
    public bool UseSystem {get{return SystemClient;}}
    public bool MultiScreen {get{return Multi(Display,Display==2?Ids(Monitors).Length:0,Screen.AllScreens.Length);}}
    public int SingleScreen(){
        if(Display==2){
            int[] ids=Ids(Monitors);
            if(ids.Length==1&&ids[0]<Screen.AllScreens.Length)return ids[0];
        }
        return -1;
    }
    public void VerifyUser(){
        User=SafeLine(User);
        if(User.Length>200||User.StartsWith("\\")||User.EndsWith("\\")||User.Count(c=>c=='\\')>1)
            throw new FormatException(@"用户名请填写账号、邮箱或 域\账号。");
    }
    public static string SafeLine(string s){
        if(s==null) return "";
        if(s.Length>512 || s.Any(c=>char.IsControl(c)||c=='\u2028'||c=='\u2029'))throw new FormatException("请移除换行和控制字符。");
        return s.Trim();
    }
    public void ParseHost(string text,int defaultPort){
        string v=SafeLine(text);
        if(v.Length==0)throw new FormatException("请输入计算机名、域名或 IP 地址。");
        string port=defaultPort.ToString();
        if(v.StartsWith("[")){
            int end=v.IndexOf(']');
            if(end<2 || (end+1<v.Length && v[end+1]!=':'))throw new FormatException("IPv6 带端口时请使用 [地址]:端口。");
            if(end+1<v.Length)port=v.Substring(end+2);
            v=v.Substring(1,end-1);
        }else if(v.Count(c=>c==':')==1){
            int j=v.IndexOf(':'); port=v.Substring(j+1);v=v.Substring(0,j);
        }
        int n;
        if(!int.TryParse(port,NumberStyles.None,CultureInfo.InvariantCulture,out n)||n<1||n>65535)throw new FormatException("端口范围是 1 到 65535。");
        IPAddress ip;
        if(IPAddress.TryParse(v,out ip)){
            if(ip.AddressFamily==AddressFamily.InterNetwork && !Regex.IsMatch(v,@"^\d{1,3}(\.\d{1,3}){3}$"))throw new FormatException("请填写完整的 IPv4 地址。");
            Host=ip.ToString();
        } else {
            string dns;
            try{dns=new IdnMapping().GetAscii(v.TrimEnd('.'));}catch{throw new FormatException("请检查计算机名。");}
            if(dns.Length>253||!Regex.IsMatch(dns,@"^[A-Za-z0-9_][A-Za-z0-9_.\-]*$")||dns.Split('.').Any(x=>x.Length<1||x.Length>63)||Regex.IsMatch(dns,@"^[\d.]+$"))throw new FormatException("请检查地址。IPv6 指定端口的格式为 [地址]:端口。");
            Host=dns;
        }
        Port=n;
    }
    public static int[] Size(string raw){
        if(raw=="自动"||raw=="保持布局")return null;
        var m=Regex.Match(raw.Trim(),@"^(\d{3,4})\s*[xX×*]\s*(\d{3,4})$");
        if(!m.Success)throw new FormatException("分辨率格式示例：1920 × 1080");
        int w=int.Parse(m.Groups[1].Value),h=int.Parse(m.Groups[2].Value);
        if(w<320||w>8192||h<200||h>8192)throw new FormatException("分辨率范围为 320 × 200 至 8192 × 8192。");
        return new[]{w,h};
    }
    public static int[] Ids(string s){
        if(string.IsNullOrWhiteSpace(s))return new int[0];
        if(!Regex.IsMatch(s,@"^\d{1,2}(,\d{1,2}){0,15}$"))throw new FormatException("请检查显示器编号。");
        return s.Split(',').Select(int.Parse).Distinct().ToArray();
    }
    public static string Layout(){return string.Join(";",Screen.AllScreens.Select(s=>s.DeviceName+" "+s.Bounds.ToString()));}
    internal static bool Adjacent(Rectangle a,Rectangle b){
        return ((a.Left==b.Right||a.Right==b.Left)&&Math.Min(a.Bottom,b.Bottom)>Math.Max(a.Top,b.Top))||
               ((a.Top==b.Bottom||a.Bottom==b.Top)&&Math.Min(a.Right,b.Right)>Math.Max(a.Left,b.Left));
    }
    public static bool Contiguous(int[] ids){
        var screens=Screen.AllScreens;
        if(ids.Length<1||ids.Any(n=>n<0||n>=screens.Length))return false;
        var visited=new HashSet<int>{ids[0]};
        for(int i=0;i<ids.Length;i++)foreach(int id in ids){
            if(visited.Any(other=>Adjacent(screens[id].Bounds,screens[other].Bounds)))visited.Add(id);
        }
        return visited.Count==ids.Length;
    }
    public string Export(){
        int[] size=Size(Resolution);
        if(Resolution=="保持布局"){var r=Screen.PrimaryScreen.Bounds;size=new[]{r.Width,r.Height};}
        var b=new StringBuilder();
        var valid=new Profile();valid.ParseHost(Host,Port);
        b.AppendLine("full address:s:"+valid.Address+(Port==3389?"":":"+valid.Port));
        b.AppendLine("server port:i:"+valid.Port);
        if(User!=""){b.AppendLine("username:s:"+SafeLine(User));b.AppendLine("prompt for credentials:i:1");}
        b.AppendLine("screen mode id:i:"+((Full||Display>0)?2:1));
        b.AppendLine("use multimon:i:"+(Display>0?1:0));
        if(Display==2){
            var ids=Ids(Monitors);if(ids.Length<1)throw new FormatException("请至少选择一台显示器。");
            b.AppendLine("selectedmonitors:s:"+string.Join(",",ids));
        }
        if(size!=null && Display==0){b.AppendLine("desktopwidth:i:"+size[0]);b.AppendLine("desktopheight:i:"+size[1]);}
        if(Resolution!="自动"&&Display==0)b.AppendLine("smart sizing:i:1");
        b.AppendLine("dynamic resolution:i:"+(size==null&&Display==0?1:0));
        if(Scale>=100&&Scale<=300){b.AppendLine("desktopscalefactor:i:"+Scale);b.AppendLine("devicescalefactor:i:100");}
        b.AppendLine("keyboardhook:i:"+(RemoteKeys?1:0));
        b.AppendLine("redirectclipboard:i:"+(Clipboard?1:0));b.AppendLine("audiomode:i:"+Math.Max(0,Math.Min(2,Sound)));
        b.AppendLine("audiocapturemode:i:"+(Microphone?1:0));
        int auto=Adaptive?1:0;
        b.AppendLine("connection type:i:"+ConnectionType);b.AppendLine("networkautodetect:i:"+auto);b.AppendLine("bandwidthautodetect:i:"+auto);
        b.AppendLine("session bpp:i:"+ColorBits);
        if(Quality!=0){
            b.AppendLine("disable wallpaper:i:"+(Effects&1));
            b.AppendLine("disable full window drag:i:"+((Effects>>1)&1));
            b.AppendLine("disable menu anims:i:"+((Effects>>2)&1));
            b.AppendLine("disable themes:i:"+((Effects>>3)&1));
            b.AppendLine("allow font smoothing:i:"+((Effects>>7)&1));
            b.AppendLine("allow desktop composition:i:"+((Effects>>8)&1));
        }
        b.AppendLine("authentication level:i:2");b.AppendLine("enablecredsspsupport:i:1");
        b.AppendLine("redirectdrives:i:0");b.AppendLine("redirectprinters:i:0");b.AppendLine("redirectsmartcards:i:0");
        return b.ToString();
    }
    public static Profile Import(string file){
        if(!Path.GetExtension(file).Equals(".rdp",StringComparison.OrdinalIgnoreCase)||new FileInfo(file).Length>1048576)throw new FormatException("请选择小于 1 MB 的 .rdp 文件。");
        var table=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in File.ReadAllLines(file)){
            var a=line.Split(new[]{':'},3);if(a.Length==3)table[a[0].Trim()]=a[2].Trim();
        }
        Func<string,string> val=k=>table.ContainsKey(k)?table[k]:"";
        Func<string,int,int> num=(k,d)=>{int x;return int.TryParse(val(k),out x)?x:d;};
        var p=new Profile();
        p.ParseHost(val("full address"),num("server port",3389));p.User=SafeLine(val("username"));
        if(p.User!=""&&val("domain")!=""&&!p.User.Contains("\\")&&!p.User.Contains("@"))p.User=SafeLine(val("domain"))+"\\"+p.User;
        p.RemoteKeys=num("keyboardhook",1)!=0;
        p.Full=num("screen mode id",1)==2;p.Clipboard=num("redirectclipboard",0)==1;
        p.Display=num("use multimon",0)==1?1:0;
        if(p.Display==1&&val("selectedmonitors")!=""){p.Display=2;p.Monitors=string.Join(",",Ids(val("selectedmonitors").Replace(" ","")));}
        if(num("dynamic resolution",0)==0&&num("desktopwidth",0)>0&&num("desktopheight",0)>0){
            p.Resolution=num("desktopwidth",0)+" × "+num("desktopheight",0);Size(p.Resolution);
        }
        p.Scale=num("desktopscalefactor",0);p.Sound=Math.Max(0,Math.Min(2,num("audiomode",0)));
        int type=num("connection type",7);
        p.Quality=type==6||(type==7&&num("allow font smoothing",0)==1&&num("allow desktop composition",0)==1)?1:type==4?2:type==1?3:0;
        return p;
    }
}
public static class Settings {
    public static string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FluentRDP");
    static string FilePath{get{return Path.Combine(Folder,"profiles.xml");}}
    public static List<Profile> Recent=new List<Profile>();
    public static void Load(){
        if(!File.Exists(FilePath))return;
        try{using(var r=XmlReader.Create(FilePath,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=200000})){
           Recent=((List<Profile>)new XmlSerializer(typeof(List<Profile>)).Deserialize(r)).Where(p=>p!=null&&p.Host!=null).Take(20).ToList();
           foreach(var p in Recent)if(p.Resolution=="自动"&&!p.DynamicOptIn)p.Resolution="保持布局";
        }}catch{Recent.Clear();}
    }
    public static void Remember(Profile p){
        Recent.RemoveAll(x=>string.Equals(x.Host,p.Host,StringComparison.OrdinalIgnoreCase)&&x.Port==p.Port);
        Recent.Insert(0,p.Copy());if(Recent.Count>20)Recent.RemoveRange(20,Recent.Count-20);
        Directory.CreateDirectory(Folder);var tmp=FilePath+"."+Guid.NewGuid().ToString("N")+".tmp";
        using(var fs=File.Create(tmp)){new XmlSerializer(typeof(List<Profile>)).Serialize(fs,Recent);}
        if(File.Exists(FilePath))File.Replace(tmp,FilePath,null);else File.Move(tmp,FilePath);
    }
    public static void Clear(){if(File.Exists(FilePath))File.Delete(FilePath);Recent.Clear();}
    public static void Native(Profile p){
        Directory.CreateDirectory(Folder);
        string path=Path.Combine(Folder,"session-"+Guid.NewGuid().ToString("N")+".rdp");
        File.WriteAllText(path,p.Export(),Encoding.Unicode);
        try{
           var proc=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"mstsc.exe"),"\""+path+"\""){UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory});
           if(proc==null)throw new InvalidOperationException("系统没有启动远程桌面。");
           var t=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(60)};
           Action clean=delegate{t.Stop();try{File.Delete(path);}catch{}};
           t.Tick+=delegate{clean();};t.Start();
           System.Windows.Application.Current.Exit+=delegate{clean();};
        }catch{File.Delete(path);throw;}
    }
}
}
