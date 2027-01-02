using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;


namespace FluentDesk {
public partial class Session {
    // On some mstscax builds, manual ARC still creates the old dialog.
    // Match the RDP reconnect template in our own process only. Never match by title.
    static class NativeReconnect {
        internal delegate bool Visit(IntPtr hwnd,IntPtr data);
        internal delegate void WindowEvent(IntPtr token,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll")] internal static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WindowEvent callback,uint process,uint thread,uint flags);
        [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(IntPtr token);
        [DllImport("user32.dll")] internal static extern bool EnumChildWindows(IntPtr root,Visit cb,IntPtr data);
        [DllImport("user32.dll")] internal static extern bool EnumThreadWindows(uint id,Visit cb,IntPtr data);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("kernel32.dll")] internal static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] internal static extern int GetDlgCtrlID(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr h,int id);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flag);
        [DllImport("user32.dll")] internal static extern bool IsChild(IntPtr parent,IntPtr child);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr h,int cmd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,System.Text.StringBuilder s,int size);
        internal static bool Matches(IntPtr h,IntPtr session){
            uint pid;
            if(session==IntPtr.Zero||GetWindowThreadProcessId(h,out pid)==0||pid!=GetCurrentProcessId())return false;
            var name=new System.Text.StringBuilder(64);
            if(GetClassName(h,name,name.Capacity)==0||name.ToString()!="#32770")return false;
            if(GetDlgItem(h,13431)==IntPtr.Zero||GetDlgItem(h,13432)==IntPtr.Zero||
               GetDlgItem(h,13433)==IntPtr.Zero||GetDlgItem(h,13434)==IntPtr.Zero||GetDlgItem(h,2)==IntPtr.Zero)return false;
            var owner=GetAncestor(h,3);
            if(owner==GetAncestor(session,3)||IsChild(session,h))return true;
            // A session has one embedded client per application process. The
            // native UI thread must not access WPF's WindowCollection.
            return owner==h;
        }
    }
    // Bind only to this session's UI thread and the threads owning child
    // windows under its own ActiveX surface. No system-wide observation.
    sealed class DialogGuard : IDisposable {
        delegate IntPtr WindowMessage(int code,IntPtr flags,IntPtr packet);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SetWindowsHookEx(int id,WindowMessage callback,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr token);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr token,int code,IntPtr flags,IntPtr packet);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
        [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr region);
        [DllImport("gdi32.dll")]static extern bool SetRectRgn(IntPtr region,int l,int t,int r,int b);
        [DllImport("user32.dll")]static extern int SetWindowRgn(IntPtr h,IntPtr region,bool redraw);
        [DllImport("user32.dll")]static extern int GetWindowRgn(IntPtr h,IntPtr region);
        const int WH_CALLWNDPROC=4, WM_INITDIALOG=0x110, WM_SHOWWINDOW=0x18, WM_STYLECHANGED=0x7D, DWMWA_CLOAK=13;
        readonly WindowMessage callback;
        readonly IntPtr owner;
        readonly System.Collections.Generic.Dictionary<uint,IntPtr> tokens=new System.Collections.Generic.Dictionary<uint,IntPtr>();
        int beforeShow,afterShow,clipErrors;
        readonly uint uiThread;
        readonly uint pid;
        internal DialogGuard(IntPtr session){
            owner=session;pid=NativeReconnect.GetCurrentProcessId();
            uiThread=GetCurrentThreadId();
            callback=BeforeMessage;
            Track(session);
        }
        internal void Track(IntPtr child){
            uint process;
            var thread=NativeReconnect.GetWindowThreadProcessId(child,out process);
            if(thread==0||process!=pid||tokens.ContainsKey(thread))return;
            if(thread!=uiThread&&!NativeReconnect.IsChild(owner,child))return;
            var token=SetWindowsHookEx(WH_CALLWNDPROC,callback,IntPtr.Zero,thread);
            if(token!=IntPtr.Zero)tokens[thread]=token;
        }
        IntPtr BeforeMessage(int code,IntPtr flags,IntPtr packet){
            // CWPSTRUCT: LPARAM, WPARAM, UINT, HWND (aligned).
            if(code==0&&packet!=IntPtr.Zero){
                int msg=Marshal.ReadInt32(packet,2*IntPtr.Size);
                if(msg==WM_INITDIALOG||msg==WM_STYLECHANGED||
                    (msg==WM_SHOWWINDOW&&Marshal.ReadIntPtr(packet,IntPtr.Size)!=IntPtr.Zero))
                    Protect(Marshal.ReadIntPtr(packet,3*IntPtr.Size));
            }
            return CallNextHookEx(IntPtr.Zero,code,flags,packet);
        }
        internal void Protect(IntPtr h){
            if(h==IntPtr.Zero||!NativeReconnect.Matches(h,owner))return;
            // DWM cloaking works for desktop popups but not WS_CHILD. The
            // native dialog can change between these forms on a mode switch.
            // Give only this dialog an empty drawing region before it paints.
            var region=CreateRectRgn(0,0,0,0);
            if(region!=IntPtr.Zero){
                // GetWindowRgn writes the existing region to its argument.
                int kind=GetWindowRgn(h,region);
                if(kind==1)DeleteObject(region);
                else{
                    bool visible=NativeReconnect.IsWindowVisible(h);
                    // On success USER32 owns the region. Never assign an existing
                    // nonempty application clipping region to the original dialog.
                    if(!SetRectRgn(region,0,0,0,0)||SetWindowRgn(h,region,false)==0){
                        DeleteObject(region);
                        System.Threading.Interlocked.Increment(ref clipErrors);
                    }else if(visible)System.Threading.Interlocked.Increment(ref afterShow);
                    else System.Threading.Interlocked.Increment(ref beforeShow);
                }
            }else{
                System.Threading.Interlocked.Increment(ref clipErrors);
            }
            if(!NativeReconnect.IsChild(owner,h)){
                int cloak=1;
                DwmSetWindowAttribute(h,DWMWA_CLOAK,ref cloak,sizeof(int));
            }
        }
        // A single local diagnostic for this test build. No addresses, names or content.
        internal void RecordRetry(bool full,string phase,int code,int extended,bool offline){
            try{
                string data="mode="+(full?"fullscreen":"window")+
                    " phase="+phase+" code="+code+" extended="+extended+" offline="+offline+
                    " early="+beforeShow+" late="+afterShow+" clipErrors="+clipErrors;
                System.IO.Directory.CreateDirectory(Settings.Folder);
                System.IO.File.WriteAllText(System.IO.Path.Combine(Settings.Folder,"reconnect-1.4.9.log"),data);
            }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
        }
        public void Dispose(){
            foreach(var token in tokens.Values)UnhookWindowsHookEx(token);
            tokens.Clear();
            GC.KeepAlive(callback);
        }
    }
    DialogGuard dialogGuard;
    void RefreshDialogThreads(){
        if(ending||dialogGuard==null||!Surface.IsHandleCreated)return;
        dialogGuard.Track(Surface.Handle);
        NativeReconnect.EnumChildWindows(Surface.Handle,delegate(IntPtr h,IntPtr unused){
            dialogGuard.Track(h);return true;
        },IntPtr.Zero);
    }
    IntPtr noticeObserver,parentObserver;
    NativeReconnect.WindowEvent onWindowShown;
    void WatchReconnectDialog(){
        if(noticeObserver!=IntPtr.Zero)return;
        const uint ObjectCreate=0x8000, ObjectShow=0x8002, ParentChange=0x800F;
        onWindowShown=delegate(IntPtr token,uint evt,IntPtr h,int obj,int child,uint thread,uint time){
            if(ending||(token!=noticeObserver&&token!=parentObserver)||obj!=0||child!=0||h==IntPtr.Zero)return;
            if((evt==ObjectCreate||evt==ParentChange||evt==ObjectShow)&&dialogGuard!=null){
                if(Surface.IsHandleCreated&&NativeReconnect.IsChild(Surface.Handle,h))dialogGuard.Track(h);
                // A new worker may create the dialog before any hosted child.
                // Check the template as soon as its controls are available.
                int id=NativeReconnect.GetDlgCtrlID(h);
                if(id==2||(id>=13431&&id<=13434))dialogGuard.Protect(NativeReconnect.GetParent(h));
            }
            if(evt==ObjectShow)SuppressLegacy(h);
        };
        noticeObserver=NativeReconnect.SetWinEventHook(ObjectCreate,ObjectShow,IntPtr.Zero,onWindowShown,NativeReconnect.GetCurrentProcessId(),0,0);
        if(noticeObserver!=IntPtr.Zero)
            parentObserver=NativeReconnect.SetWinEventHook(ParentChange,ParentChange,IntPtr.Zero,onWindowShown,NativeReconnect.GetCurrentProcessId(),0,0);
    }
    void StopWatchingDialog(){
        if(noticeObserver!=IntPtr.Zero)NativeReconnect.UnhookWinEvent(noticeObserver);
        if(parentObserver!=IntPtr.Zero)NativeReconnect.UnhookWinEvent(parentObserver);
        parentObserver=noticeObserver=IntPtr.Zero;onWindowShown=null;
    }
    void SuppressLegacy(IntPtr h){
        if(!ending&&NativeReconnect.IsWindowVisible(h)&&NativeReconnect.Matches(h,new WindowInteropHelper(this).Handle)){
            if(dialogGuard!=null)dialogGuard.Protect(h);
            NativeReconnect.ShowWindowAsync(h,0); // Do not close it, which would cancel recovery.
        }
    }
    internal void HideDuplicateReconnect(){
        if(ending||reconnect==null||!Surface.IsHandleCreated)return;
        var host=new WindowInteropHelper(this).Handle;
        if(host==IntPtr.Zero)return;
        NativeReconnect.Visit visit=delegate(IntPtr h,IntPtr unused){SuppressLegacy(h);return true;};
        NativeReconnect.EnumChildWindows(host,visit,IntPtr.Zero);
        // Catch windows that were created before the ARC event.
        using(var process=System.Diagnostics.Process.GetCurrentProcess()){
            foreach(System.Diagnostics.ProcessThread t in process.Threads){
                using(t)NativeReconnect.EnumThreadWindows((uint)t.Id,visit,IntPtr.Zero);
            }
        }
    }
}
}
