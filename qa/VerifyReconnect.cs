using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using System.IO;
using FluentDesk;
class VerifyReconnect {
    delegate IntPtr DlgProc(IntPtr h,uint msg,IntPtr w,IntPtr l);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr LoadLibraryEx(string s,IntPtr ptr,int flags);
    [DllImport("kernel32.dll")]static extern bool FreeLibrary(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateDialogParam(IntPtr m,IntPtr n,IntPtr owner,DlgProc cb,IntPtr par);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateDialogIndirectParam(IntPtr m,byte[] template,IntPtr owner,DlgProc cb,IntPtr par);
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr a,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern bool DestroyWindow(IntPtr h);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
    static bool Cloaked(IntPtr h){
        int cloak;
        return DwmGetWindowAttribute(h,14,out cloak,4)==0&&(cloak&1)!=0;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindResource(IntPtr m,IntPtr id,IntPtr type);
    [DllImport("kernel32.dll")]static extern IntPtr LoadResource(IntPtr m,IntPtr resource);
    [DllImport("kernel32.dll")]static extern IntPtr LockResource(IntPtr resource);
    [DllImport("kernel32.dll")]static extern int SizeofResource(IntPtr m,IntPtr resource);
    [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr r);
    [DllImport("user32.dll")]static extern int GetWindowRgn(IntPtr h,IntPtr r);
    static bool EmptyClip(IntPtr h){
        var r=CreateRectRgn(0,0,0,0);
        try{return GetWindowRgn(h,r)==1;}finally{DeleteObject(r);}
    }
    static IntPtr ChildDialog(IntPtr m,IntPtr parent,DlgProc cb){
        var res=FindResource(m,(IntPtr)13420,(IntPtr)5);
        var data=new byte[SizeofResource(m,res)];
        Marshal.Copy(LockResource(LoadResource(m,res)),data,0,data.Length);
        // Exercise a child of the embedded control, not an owned desktop popup.
        int offset=BitConverter.ToUInt16(data,2)==65535?15:3;
        data[offset]=(byte)((data[offset]&0x7f)|0x40);
        return CreateDialogIndirectParam(m,data,parent,cb,IntPtr.Zero);
    }
    static void ShowOffscreen(IntPtr h){
        if(h==IntPtr.Zero||!SetWindowPos(h,IntPtr.Zero,-30000,-30000,0,0,0x55))throw new Exception("template unavailable");
    }
    static void Flush(){
        var loop=new DispatcherFrame();
        var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
        t.Tick+=delegate{loop.Continue=false;t.Stop();};t.Start();Dispatcher.PushFrame(loop);
    }
    const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Assert(bool ok,string message){
        if(!ok)throw new Exception(message);
        File.AppendAllText("native-qa.txt","PASS "+message+Environment.NewLine);
    }
    [DllImport("user32.dll")]static extern IntPtr SetParent(IntPtr h,IntPtr parent);
    static void WorkerCase(Session s,IntPtr m){
        // A separate UI thread, with a test-only child under the embedded surface.
        IntPtr host=s.Surface.Handle;
        var ready=new System.Threading.ManualResetEvent(false);
        var show=new System.Threading.ManualResetEvent(false);
        bool before=false,first=false;
        Exception failure=null;
        var worker=new System.Threading.Thread(delegate(){
            try{
                using(var parent=new System.Windows.Forms.Panel()){
                    var handle=parent.Handle;
                    SetParent(handle,host);
                    ready.Set();
                    if(!show.WaitOne(3000))throw new Exception("test worker timed out");
                    DlgProc cb=delegate{return IntPtr.Zero;};
                    var d=CreateDialogParam(m,(IntPtr)13420,handle,cb,IntPtr.Zero);
                    before=Cloaked(d);
                    bool beforeClip=EmptyClip(d);
                    ShowOffscreen(d);first=Cloaked(d);
                    File.AppendAllText("native-qa.txt","worker dwm before="+before+" first="+first+" clipped before="+beforeClip+" first="+EmptyClip(d)+Environment.NewLine);
                    DestroyWindow(d);GC.KeepAlive(cb);
                }
            }catch(Exception ex){failure=ex;}
        });
        worker.IsBackground=true;worker.SetApartmentState(System.Threading.ApartmentState.STA);worker.Start();
        for(int i=0;i<5&&!ready.WaitOne(0)&&worker.IsAlive;i++)Flush();
        if(failure!=null)throw failure;
        if(!ready.WaitOne(0))throw new Exception("test worker not ready");
        Flush();
        // Rely on production child creation notifications without calling refresh.
        show.Set();
        for(int i=0;i<5&&worker.IsAlive;i++)Flush();
        if(failure!=null)throw failure;
        Assert(!worker.IsAlive&&before&&first,"RDP child UI thread protected before first show");
    }
    [STAThread]static int Main(){
        File.WriteAllText("native-qa.txt","");
        try{
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Settings.Folder=System.IO.Path.Combine(Environment.CurrentDirectory,"native-qa-profile");
            var l=new Launcher();var p=new Profile{Host="studio.example.com",Full=true};
            var s=new Session(l,p,true){Opacity=0,ShowInTaskbar=false,ShowActivated=false};s.Show();Flush();
            var m=LoadLibraryEx(Environment.SystemDirectory+@"\zh-CN\mstscax.dll.mui",IntPtr.Zero,34);
            DlgProc cb=delegate{return IntPtr.Zero;};
            var template=new byte[24];template[3]=0x80;template[14]=100;template[16]=50;
            var control=CreateDialogIndirectParam(IntPtr.Zero,template,s.Surface.Handle,cb,IntPtr.Zero);
            ShowOffscreen(control);
            Assert(IsWindowVisible(control)&&!Cloaked(control),"ordinary dialog not affected");
            Assert(s.WindowStyle==WindowStyle.None,"started fullscreen");
            s.SetFull(false);Flush();
            Assert(s.WindowStyle==WindowStyle.SingleBorderWindow,"restored to window");
            var embedded=ChildDialog(m,s.Surface.Handle,cb);
            Assert(embedded!=IntPtr.Zero,"created child template");
            SetWindowPos(embedded,IntPtr.Zero,4,4,0,0,0x55);
            File.AppendAllText("native-qa.txt","immediate child visible="+IsWindowVisible(embedded)+" cloaked="+Cloaked(embedded)+" clipped="+EmptyClip(embedded)+Environment.NewLine);
            Assert(EmptyClip(embedded),"child not drawable on first frame after restore");
            DestroyWindow(embedded);
            var old=CreateDialogParam(m,(IntPtr)13420,s.Surface.Handle,cb,IntPtr.Zero);
            Assert(Cloaked(old),"native RDP template cloaked before first show");
            ShowOffscreen(old);
            Assert(Cloaked(old),"first synchronous show is not composited");Flush();
            Assert(Cloaked(old),"first dialog still not painted before ARC");
            typeof(Session).GetMethod("OnRetry",flags).Invoke(s,new object[]{260,1,null});Flush();
            var modern=(Window)typeof(Session).GetField("reconnect",flags).GetValue(s);
            Assert(!IsWindowVisible(old)&&modern.IsVisible,"only new dialog visible on first retry");
            ShowOffscreen(old);Assert(Cloaked(old),"repeat show is not composited");Flush();
            Assert(!IsWindowVisible(old)&&modern.IsVisible,"suppress late reappearance");
            var other=CreateDialogParam(m,(IntPtr)13420,IntPtr.Zero,cb,IntPtr.Zero);
            Assert(Cloaked(other),"unowned template cloaked before display");
            ShowOffscreen(other);Flush();
            Assert(!IsWindowVisible(other)&&modern.IsVisible,"unowned RDP popup during ARC");
            typeof(Session).GetMethod("Reconnected",flags).Invoke(s,null);Flush();
            ShowOffscreen(old);Flush();
            Assert(Cloaked(old)&&!modern.IsVisible,"reused native template remains cloaked");
            Assert(IsWindowVisible(control)&&!Cloaked(control),"ordinary dialog stays visible across retry");
            DestroyWindow(control);DestroyWindow(old);DestroyWindow(other);
            for(int i=0;i<20;i++){
                var repeat=CreateDialogParam(m,(IntPtr)13420,s.Surface.Handle,cb,IntPtr.Zero);
                ShowOffscreen(repeat);
                if(!Cloaked(repeat))throw new Exception("unprotected first frame "+i);
                DestroyWindow(repeat);
            }
            Assert(true,"20 consecutive dialog creations cloaked on first synchronous show");
            WorkerCase(s,m);
            for(int i=0;i<4;i++){
                s.SetFull(true);Flush();s.SetFull(false);
                var child=ChildDialog(m,s.Surface.Handle,cb);
                SetWindowPos(child,IntPtr.Zero,4,4,0,0,0x55);
                Assert(EmptyClip(child),"immediate child after restore "+i);
                typeof(Session).GetMethod("OnRetry",flags).Invoke(s,new object[]{260,1,null});Flush();
                var prompt=(Window)typeof(Session).GetField("reconnect",flags).GetValue(s);
                Assert(prompt.IsVisible&&!IsWindowVisible(child)&&!EmptyClip(new System.Windows.Interop.WindowInteropHelper(prompt).Handle),"new window remains visible "+i);
                typeof(Session).GetMethod("Reconnected",flags).Invoke(s,null);Flush();
                Assert(!prompt.IsVisible,"recovered "+i);
                DestroyWindow(child);
            }
            Assert(File.ReadAllText(Path.Combine(Settings.Folder,"reconnect-1.4.9.log")).Contains("mode=window"),"window-mode diagnostic");
            s.Close();Flush();
            var after=CreateDialogParam(m,(IntPtr)13420,IntPtr.Zero,cb,IntPtr.Zero);
            ShowOffscreen(after);
            Assert(!Cloaked(after)&&IsWindowVisible(after),"guard released after session close");
            DestroyWindow(after);FreeLibrary(m);GC.KeepAlive(cb);
            l.W.Close();app.Shutdown();return 0;
        }catch(Exception e){File.AppendAllText("native-qa.txt",e.ToString());return 1;}
    }
}
