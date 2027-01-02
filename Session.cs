using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Forms.Integration;
using Forms=System.Windows.Forms;
using RdpInterop;
namespace FluentDesk {
public class RdpSurface:Forms.AxHost {
    public RdpSurface():base("A0C63C30-F08D-4AB4-907C-34905D770C7D"){}
    public IMsRdpClient9 Client {get{return (IMsRdpClient9)GetOcx();}}
    public IMsRdpClientNonScriptable5 Security {get{return (IMsRdpClientNonScriptable5)GetOcx();}}
    Guid iid=typeof(IMsTscAxEvents).GUID;
    List<KeyValuePair<int,Delegate>> handlers=new List<KeyValuePair<int,Delegate>>();
    public void On(int id,Delegate fn){
        ComEventsHelper.Combine(GetOcx(),iid,id,fn);
        handlers.Add(new KeyValuePair<int,Delegate>(id,fn));
    }
    public void Detach(){
        foreach(var h in handlers)try{ComEventsHelper.Remove(GetOcx(),iid,h.Key,h.Value);}catch{}
        handlers.Clear();
    }
    internal void ConfigureMonitors(string selected){
        Security.UseMultimon=true;
        if(!Security.UseMultimon)throw new InvalidOperationException("本机 RDP 控件未启用多屏，请改用单屏。");
        if(selected!=null){
            object ids=selected;
            try{((IMsRdpExtendedSettings)GetOcx()).set_Property("SelectedMonitors",ref ids);}
            catch(COMException ex){throw new InvalidOperationException("此系统不支持指定多块屏幕，请改选所有显示器或单屏。",ex);}
        }
    }
    internal bool TryEnable(string key){
        object value=true;
        try{((IMsRdpExtendedSettings)GetOcx()).set_Property(key,ref value);return true;}
        catch(COMException){return false;}
        catch(ArgumentException){return false;}
        catch(InvalidCastException){return false;}
        catch(NotSupportedException){return false;}
    }
    internal bool hardwareRequested,urcpRequested;
    public void SetScale(int scale){
        var opt=(IMsRdpExtendedSettings)GetOcx();
        object factor=(uint)scale;
        opt.set_Property("DesktopScaleFactor",ref factor);
        object device=(uint)100;opt.set_Property("DeviceScaleFactor",ref device);
    }
}
public partial class Session:Window {
    readonly Launcher parent; public Profile P; public RdpSurface Surface;
    WindowsFormsHost holder;Grid viewport;DockPanel inner; Border bar;Window floating;
    // Native siblings share a z-order. A WPF overlay cannot cover the ActiveX HWND.
    internal readonly Forms.Panel LoginCover=new Forms.Panel{BackColor=System.Drawing.Color.White,Dock=Forms.DockStyle.Fill,TabStop=false};
    Flyout activeMenu;TextBlock displayChevron;int stableWidth,stableHeight;
    internal Button DisplayButton{get{return displayButton;}}
    internal int StableWidth{get{return stableWidth;}}
    internal int StableHeight{get{return stableHeight;}}
    Button displayButton,pin,expand;
    TextBlock metric;
    bool testing,logged,ending,full,pinned=true,menuOpen,ready;
    DispatcherTimer resize=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(380)};
    DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(180)};
    int lastW,lastH,lastScale;
    readonly int initialQuality;
    double posX=0.5;Rect saved;WindowState prevState; DateTime lastOver;
    public Exception TestFailure;
    internal Window BarWindow { get { return floating; } }
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    readonly MonitorPlan plan;
    bool singleFallback;
    [StructLayout(LayoutKind.Sequential)]struct Box{public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Box rect);
    public Session(Launcher launch,Profile profile,bool test):this(launch,profile,test,MonitorPlan.Current(profile)){}
    internal Session(Launcher launch,Profile profile,bool test,MonitorPlan layout){
        plan=layout;UseLayoutRounding=true;SnapsToDevicePixels=true;
        parent=launch;P=profile;initialQuality=profile.Quality;testing=test;Title=P.Endpoint+"  ·  FluentRDP";Icon=Ui.Icon();
        Width=Math.Min(1190,SystemParameters.WorkArea.Width*.9);Height=Math.Min(786,SystemParameters.WorkArea.Height*.88);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;MinWidth=520;MinHeight=330;
        Background=Brushes.White;FontFamily=new FontFamily("Microsoft YaHei UI");FontSize=14;
        inner=new DockPanel();Content=inner;
        bar=Toolbar();DockPanel.SetDock(bar,Dock.Top);inner.Children.Add(bar);
        viewport=new Grid{ClipToBounds=true,Background=Brushes.White};inner.Children.Add(viewport);
        holder=new WindowsFormsHost{Background=Brushes.White};viewport.Children.Add(holder);viewport.SizeChanged+=delegate{FitLocal();};
        var frame=new Forms.Panel{BackColor=System.Drawing.Color.White,TabStop=false};
        Surface=new RdpSurface();((System.ComponentModel.ISupportInitialize)Surface).BeginInit();
        Surface.Dock=Forms.DockStyle.Fill;
        frame.Controls.Add(LoginCover);frame.Controls.Add(Surface);
        holder.Child=frame;((System.ComponentModel.ISupportInitialize)Surface).EndInit();
        LoginCover.BringToFront();
        holder.SizeChanged+=delegate{QueueResize();};
        Surface.ClientSizeChanged+=delegate{
            if(ready&&!ending&&plan==null)Later(SyncSampling);
        };
        resize.Tick+=delegate{resize.Stop();if(plan==null&&logged&&P.Resolution=="自动")RefreshDisplay(false);};
        timer.Tick+=delegate{AutoHide();};
        SourceInitialized+=delegate{
            Ui.Frame(this);
            if(plan!=null)HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(DisplayMessage);
        };
        Loaded+=delegate{
            try{
                bool startFull=P.Full||P.Display!=0;
                UpdateLayout();Init();
                if(!testing&&P.User.Length>0){
                    if(!Login.Ask(parent,this,P,Surface)){
                        parent.Status("已取消登录，可以修改用户名。");ending=true;Close();return;
                    }
                }
                if(startFull){
                    SetFull(true);UpdateLayout();
                    if(plan==null){
                        var d=Pixels();Surface.Client.DesktopWidth=d[0];Surface.Client.DesktopHeight=d[1];
                    }
                }
                if(!testing){
                    if(plan!=null&&plan.Topology!=Profile.Layout())throw new InvalidOperationException("显示器布局已变化，请重新选择。");
                    parent.W.Hide();
                    Surface.Client.Connect();
                    Surface.Focus();
                }
            }catch(Exception e){
                TestFailure=e;
                if(!testing){parent.Status("内嵌连接失败，可在「体验」选择系统 MSTSC。"+Ui.Err(e),true);ending=true;Close();}
            }
        };
        Closing+=(o,e)=>{
            if(!testing&&!ending&&logged&&reconnect==null&&MessageBox.Show(this,"要断开当前远程连接吗？","远程桌面连接",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){e.Cancel=true;return;}
            ending=true;if(!testing)System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged-=NetworkChanged;
            StopWatchingDialog();ClearReconnect();resize.Stop();timer.Stop();if(activeMenu!=null)activeMenu.Close();
            if(floating!=null){floating.Content=null;floating.Close();floating=null;}
            try{Surface.Detach();}catch{}
            try{Surface.Client.Disconnect();}catch(COMException){}
            try{Surface.Security.ResetPassword();}catch{}
        };
        Closed+=delegate{
            if(dialogGuard!=null){dialogGuard.Dispose();dialogGuard=null;}
            try{holder.Dispose();}catch{}
            if(!testing){parent.W.Show();parent.W.Activate();}
        };
        Activated+=delegate{RestoreRemoteFocus();};
        StateChanged+=delegate{
            if(reconnect!=null&&WindowState!=WindowState.Minimized){
                if(!reconnect.IsVisible)reconnect.Show();
                PositionReconnect();
            }
            if(full&&floating!=null&&WindowState!=WindowState.Minimized){PlaceBar();lastOver=DateTime.Now;}};
        PreviewKeyDown+=(o,e)=>{if((e.Key==Key.Pause||e.Key==Key.Cancel)&&(Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Alt))==(ModifierKeys.Control|ModifierKeys.Alt)){e.Handled=true;SetFull(!full);}};
    }
    IntPtr DisplayMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled){
        if(message==0x7e&&plan!=null)Later(delegate{
            if(!ready||plan.Topology==Profile.Layout())return;
            if(full)SetFull(false);
            metric.Text="布局已变";metric.ToolTip="请重新连接以更新多屏布局。";
        });
        return IntPtr.Zero;
    }
    void Later(Action a){Dispatcher.BeginInvoke(new Action(delegate{if(!ending)a();}));}
    void Init(){
        Surface.CreateControl();var c=Surface.Client;
        // A server-side interactive logon notice must remain actionable.
        Surface.On(22,new Action<int>(code=>Later(RevealRemote)));
        Surface.On(3,new Action(()=>Later(LoggedIn)));
        Surface.On(4,new Action<int>(reason=>Later(()=>Disconnected(reason))));
        Surface.On(8,new Action(()=>Later(()=>SetFull(true))));
        Surface.On(9,new Action(()=>Later(()=>SetFull(false))));
        Surface.On(10,new Action<int>(err=>Later(()=>Fail("远程桌面错误 "+err))));
        Surface.On(14,new Action(()=>Later(()=>WindowState=WindowState.Minimized)));
        Surface.On(32,new Action<uint,int,int>((quality,speed,latency)=>Later(delegate{
            if(!logged||reconnect!=null)return;
            metric.Text=latency>0&&latency<60000?latency+" ms":"已连接";
            metric.ToolTip="RDP 网络质量  "+(quality>=1&&quality<=4?quality+"/4":"—")+(speed>0?"\n带宽估计  "+speed+" Kbps":"");
        })));
        Surface.On(12,new Action<int,int>((w,h)=>Later(SyncSampling)));

        c.Server=P.Host;
        P.VerifyUser();
        c.ColorDepth=P.ColorBits;c.ConnectingText="";c.DisconnectedText="";
        var adv=c.AdvancedSettings9;
        adv.RDPPort=P.Port;adv.AuthenticationLevel=2;adv.EnableCredSspSupport=true;
        adv.EnableAutoReconnect=true;RegisterReconnect();adv.DisplayConnectionBar=false;adv.ContainerHandledFullScreen=1;
        adv.RedirectClipboard=P.Clipboard;adv.RedirectDrives=false;adv.RedirectPrinters=false;
        adv.RedirectSmartCards=false;adv.RedirectPorts=false;adv.RedirectDevices=false;
        adv.AudioCaptureRedirectionMode=P.Microphone;adv.AudioRedirectionMode=(uint)P.Sound;
        adv.SmartSizing=true;adv.GrabFocusOnConnect=true;
        adv.NetworkConnectionType=(uint)P.ConnectionType;adv.BandwidthDetection=P.Adaptive;
        Surface.hardwareRequested=Surface.TryEnable("EnableHardwareMode");
        Surface.urcpRequested=Surface.TryEnable("UseURCP");
        if(P.Quality!=0)adv.PerformanceFlags=P.Effects;
        var security=Surface.Security;
        bool choose=P.User.Length==0;
        security.AllowCredentialSaving=false;
        security.AllowPromptingForCredentials=choose;security.PromptForCredentials=choose;
        security.PromptForCredsOnClient=choose;
        if(!choose)Login.ApplyName(c,P.User);
        if(c.SecuredSettingsEnabled!=0){
            // Our borderless fullscreen is not necessarily ActiveX fullscreen.
            c.SecuredSettings3.KeyboardHookMode=P.RemoteKeys?1:0;
            if(P.RemoteKeys)try{adv.EnableWindowsKey=1;}catch(COMException){}
        }
        if(plan!=null){
            stableWidth=plan.Bounds.Width;stableHeight=plan.Bounds.Height;
            c.DesktopWidth=stableWidth;c.DesktopHeight=stableHeight;
            Surface.ConfigureMonitors(plan.Selection);
            FitLocal();ready=true;return;
        }
        if(P.Resolution=="保持布局"){
            var screen=Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle);
            int id=P.SingleScreen();if(id>=0)screen=Forms.Screen.AllScreens[id];
            stableWidth=screen.Bounds.Width;stableHeight=screen.Bounds.Height;
        }else if(P.Resolution!="自动"){
            var fixedSize=Profile.Size(P.Resolution);stableWidth=fixedSize[0];stableHeight=fixedSize[1];
        }
        FitLocal();
        int[] dims=Pixels();c.DesktopWidth=dims[0];c.DesktopHeight=dims[1];
        try{Surface.SetScale(dims[2]);}catch(COMException){}
        ready=true;
    }
    internal static Size Fit(double w,double h,int targetW,int targetH){
        double k=Math.Min(w/targetW,h/targetH);return new Size(targetW*k,targetH*k);
    }
    // Bypass interpolation only for a verified 1:1 single-screen surface.
    void SyncSampling(){
        if(!ready||ending||plan!=null||WindowState==WindowState.Minimized)return;
        try{
            var c=Surface.Client;
            var size=Surface.ClientSize;
            bool native=full && P.Resolution!="自动" && size.Width>0 && size.Height>0
                && size.Width==c.DesktopWidth && size.Height==c.DesktopHeight;
            var adv=c.AdvancedSettings9;
            if(adv.SmartSizing==native)adv.SmartSizing=!native;
        }catch(COMException){/* Older controls may reject changes during negotiation. */}
    }
    void FitLocal(){
        if(holder==null)return;
        if((plan==null&&P.Resolution=="自动")||stableWidth<1||stableHeight<1){
            holder.Width=holder.Height=double.NaN;return;
        }
        if(viewport.ActualWidth<=0||viewport.ActualHeight<=0)return;
        if(full && plan==null){
            var source=PresentationSource.FromVisual(this);
            if(source!=null){
                var matrix=source.CompositionTarget.TransformToDevice;
                if(Math.Abs(viewport.ActualWidth*matrix.M11-stableWidth)<1.5 &&
                   Math.Abs(viewport.ActualHeight*matrix.M22-stableHeight)<1.5){
                    holder.Width=holder.Height=double.NaN;
                    return;
                }
            }
        }
        var box=Fit(viewport.ActualWidth,viewport.ActualHeight,stableWidth,stableHeight);
        holder.HorizontalAlignment=HorizontalAlignment.Stretch;holder.VerticalAlignment=VerticalAlignment.Stretch;
        holder.Width=box.Width;holder.Height=box.Height;
    }
    int[] Pixels(){
        var dims=Profile.Size(P.Resolution);
        var mat=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;
        int w=(int)Math.Round(viewport.ActualWidth*mat.M11),h=(int)Math.Round(viewport.ActualHeight*mat.M22);
        if(P.Resolution=="保持布局"&&stableWidth>0){w=stableWidth;h=stableHeight;}
        if(dims!=null){w=dims[0];h=dims[1];}
        int factor=P.Scale>0?P.Scale:(int)Math.Round(100*mat.M11);
        return new[]{Math.Max(320,Math.Min(w,8192)),Math.Max(200,Math.Min(h,8192)),Math.Max(100,Math.Min(300,factor))};
    }
    internal void RevealRemote(){
        // Restore the normal session background only when the remote surface is ready.
        Background=viewport.Background=holder.Background=Brushes.Black;
        LoginCover.Parent.BackColor=System.Drawing.Color.Black;
        LoginCover.Hide();Surface.Invalidate(true);
    }
    void LoggedIn(){
        ClearReconnect();
        if(plan!=null){
            try{
                int count=(int)Surface.Security.RemoteMonitorCount;
                if(count>0&&count!=plan.Screens.Length){
                    singleFallback=true;
                    if(full)SetFull(false);
                    if(Surface.Client.DesktopWidth>0&&Surface.Client.DesktopHeight>0){
                        stableWidth=Surface.Client.DesktopWidth;stableHeight=Surface.Client.DesktopHeight;FitLocal();
                    }
                    MessageBox.Show(this,"远端返回 "+count+" 块屏幕，与请求的 "+plan.Screens.Length+" 块不符。已切换到窗口显示，请检查远端多屏策略或重新连接。","多屏布局");
                }
            }catch(COMException){/* Some older servers do not expose the monitor count. */}
        }else if(P.Resolution!="自动"){
            var remote=Surface.Client;
            if(remote.DesktopWidth>0&&remote.DesktopHeight>0){stableWidth=remote.DesktopWidth;stableHeight=remote.DesktopHeight;FitLocal();}
        }
        SyncSampling();RevealRemote();
        RefreshDialogThreads();
        logged=true;metric.Text="已连接";parent.Status("");parent.Remember(P);
        if(full){pinned=true;pin.Content=Ui.Glyph("\uE77A",15);lastOver=DateTime.Now;PlaceBar();if(!floating.IsVisible)floating.Show();}
        Surface.Focus();QueueResize();
    }
    void Disconnected(int code){
        if(ending)return;
        int extended=-1;string msg="";
        try{var c=Surface.Client;extended=(int)c.ExtendedDisconnectReason;msg=c.GetErrorDescription((uint)code,(uint)extended);}catch(COMException){}
        if(AfterDisconnect(code,extended))return;
        if(logged&&(code==0||code==1||code==2||code==3)){parent.Status("远程会话已结束。");ending=true;Close();return;}
        Fail("连接已断开（"+code+"）  "+msg);
    }
    void Fail(string message){parent.Status(message,true);ending=true;Close();}
    void QueueResize(){if(reconnect!=null||plan!=null||P.Resolution!="自动"||!ready||!logged||ending||WindowState==WindowState.Minimized)return;resize.Stop();resize.Start();}
    bool RefreshDisplay(bool manual){
        if(plan!=null||!logged||ending||WindowState==WindowState.Minimized)return false;
        var d=Pixels();
        if(!manual&&lastW==d[0]&&lastH==d[1]&&lastScale==d[2])return true;
        try{
            Surface.Client.UpdateSessionDisplaySettings((uint)d[0],(uint)d[1],(uint)Math.Max(10,d[0]*2540/(96*d[2])),(uint)Math.Max(10,d[1]*2540/(96*d[2])),0,(uint)d[2],100);
            lastW=d[0];lastH=d[1];lastScale=d[2];return true;
        }catch(Exception ex){
            if(manual)MessageBox.Show(this,"远程系统未接受显示变更。仍可使用窗口缩放。\n"+Ui.Err(ex),"显示设置");
            else {metric.Text="画面缩放";metric.ToolTip="远程系统没有接受动态分辨率请求。";}
            return false;
        }
    }
    void Change(string mode,int factor){
        if(!logged)return;
        if(mode==P.Resolution&&factor==P.Scale)return;
        if(MessageBox.Show(this,"此操作会改变远端分辨率或缩放，可能导致远程桌面图标重新排列。\n\n只想调整画面大小时，请保留「仅缩放画面」，然后调整本地窗口。\n\n仍要修改远端显示吗？","更改远端显示",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        string old=P.Resolution;int scale=P.Scale;
        P.Resolution=mode;P.Scale=factor;
        if(!RefreshDisplay(true)){P.Resolution=old;P.Scale=scale;return;}
        P.DynamicOptIn=mode=="自动";
        stableWidth=lastW;stableHeight=lastH;FitLocal();parent.Fill(P);parent.Remember(P);Surface.Focus();
    }
    void LockCurrent(){
        if(!logged||plan!=null)return;
        resize.Stop();
        var c=Surface.Client;
        stableWidth=c.DesktopWidth;stableHeight=c.DesktopHeight;
        if(stableWidth<=0||stableHeight<=0){stableWidth=Pixels()[0];stableHeight=Pixels()[1];}
        P.Resolution=stableWidth+" × "+stableHeight;P.DynamicOptIn=false;
        FitLocal();parent.Fill(P);parent.Remember(P);Surface.Focus();
    }
    Button Tool(string icon,string tip,Action a){
        var b=Ui.Btn("",a);b.Style=(Style)parent.W.Resources["Plain"];b.Content=Ui.Glyph(icon,15);b.Width=36;b.ToolTip=tip;
        return b;
    }
    Border Toolbar(){
        var wrap=new Border{Height=44,Padding=new Thickness(5,2,5,2),BorderThickness=new Thickness(0,0,0,1)};
        wrap.SetResourceReference(Border.BackgroundProperty,"Bar");wrap.SetResourceReference(Border.BorderBrushProperty,"Edge");
        var d=new DockPanel();wrap.Child=d;
        pin=Tool("\uE77A","取消固定后自动隐藏，再次点击可固定",delegate{pinned=!pinned;pin.Content=Ui.Glyph(pinned?"\uE77A":"\uE718",15);lastOver=DateTime.Now;RestoreRemoteFocus();});
        pin.Visibility=Visibility.Collapsed;d.Children.Add(pin);
        d.Children.Add(new Image{Source=Ui.Icon(),Width=25,Height=25,Margin=new Thickness(7,0,9,0)});
        var brand=Ui.Label("FluentRDP",13,"Accent");brand.FontWeight=FontWeights.SemiBold;
        brand.Margin=new Thickness(0,0,12,0);brand.FontFamily=new FontFamily("Segoe UI");d.Children.Add(brand);
        var right=Ui.H();DockPanel.SetDock(right,Dock.Right);d.Children.Add(right);
        metric=Ui.Label("",12,"Muted");metric.Margin=new Thickness(8,0,14,0);right.Children.Add(metric);
        AddFileButton(right);
        displayButton=Ui.Btn("",ShowMenu);displayButton.Style=(Style)parent.W.Resources["Plain"];
        var cap=Ui.H();cap.Children.Add(Ui.Glyph("\uE7F4",15));cap.Children.Add(Ui.Label("  显示  ",13));displayChevron=Ui.Glyph("\uE70D",10);cap.Children.Add(displayChevron);displayButton.Content=cap;right.Children.Add(displayButton);
        expand=Tool("\uE740","全屏 / 还原",()=>SetFull(!full));right.Children.Add(expand);
        right.Children.Add(Tool("\uE921","最小化",()=>WindowState=WindowState.Minimized));
        right.Children.Add(Tool("\uE711","断开连接",()=>Close()));
        var address=Ui.Label(P.Endpoint);address.FontFamily=new FontFamily("Segoe UI");address.FontWeight=FontWeights.SemiBold;
        address.TextTrimming=TextTrimming.CharacterEllipsis;address.ToolTip=P.Endpoint;
        address.MouseLeftButtonDown+=(o,e)=>{
            if(e.ClickCount==2){SetFull(!full);return;}
            if(full&&floating!=null){
                var win=floating;
                try{win.DragMove();}catch{}
                if(floating!=null&&plan!=null){
                    Box b;if(GetWindowRect(new WindowInteropHelper(floating).Handle,out b))
                        posX=Math.Max(0,Math.Min(1,(double)(b.Left-plan.Primary.Left)/Math.Max(1,plan.Primary.Width-(b.Right-b.Left))));
                    PlaceBar();
                }else if(floating!=null){posX=Math.Max(0,Math.Min(1,(win.Left-Left)/Math.Max(1,ActualWidth-win.Width)));PlaceBar();}
            }
        };d.Children.Add(address);return wrap;
    }
    void RestoreRemoteFocus(){
        if(testing||ending||!logged)return;
        Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate{
            if(ending||!logged||reconnect!=null||menuOpen||WindowState==WindowState.Minimized||!IsEnabled)return;
            if(floating!=null&&floating.IsActive)Activate();
            if(IsActive&&!Surface.IsDisposed&&Surface.CanFocus&&!Surface.ContainsFocus)Surface.Focus();
        }));
    }
    void ShowMenu(){
        if(reconnect!=null){reconnect.Activate();return;}
        OpenToolbarMenu(displayButton,displayChevron,m=>BuildMenu(m,0,logged));
    }
    internal void BuildMenu(Flyout m,int page,bool canChange){
        Action home=()=>BuildMenu(m,0,canChange);
        if(page==4&&plan!=null){
            m.Reset(home);m.Add("\uE72B","屏幕布局",home,"本机选择",false,false,true,true);
            m.Line();
            int[] ids=plan.Selection==null?null:Profile.Ids(plan.Selection);
            for(int i=0;i<plan.Screens.Length;i++){
                var rect=plan.Screens[i];
                var row=new DockPanel{Margin=new Thickness(13,9,12,9)};
                var dimensions=Ui.Label(rect.Width+" × "+rect.Height,13,"Muted");
                DockPanel.SetDock(dimensions,Dock.Right);row.Children.Add(dimensions);
                row.Children.Add(Ui.Label("屏幕 "+((ids==null?i:ids[i])+1)+(rect==plan.Primary?"  ·  主屏":""),14,rect==plan.Primary?"Accent":"Ink"));
                m.Rows.Children.Add(row);
            }
            m.Line();
            var help=Ui.Label("切换屏幕需重新连接。",12,"Muted");help.Margin=new Thickness(13,5,10,7);m.Rows.Children.Add(help);
            return;
        }
        if(page==3){
            m.Reset(home);
            m.Add("\uE72B","画质",home,"当前 · "+Profile.Modes[initialQuality],false,false,true,true);
            m.Line();
            var notes=new[]{"按网络调整","平滑文字，自适应带宽","平滑文字，减少特效","降低色深与特效"};
            var glyphs=new[]{"\uE701","\uE91B","\uE9E9","\uE945"};
            for(int i=0;i<Profile.Modes.Length;i++){
                int option=i;
                m.Add(glyphs[i],Profile.Modes[i],delegate{
                    P.Quality=option;parent.PrepareQuality(P);BuildMenu(m,3,canChange);
                },notes[i],P.Quality==i,false,canChange,true);
            }
            m.Line();
            var hint=Ui.Label(initialQuality==P.Quality?"更改画质将在下次连接时生效":"下次连接使用「"+Profile.Modes[P.Quality]+"」",12,initialQuality==P.Quality?"Muted":"Accent");
            hint.Margin=new Thickness(14,6,4,9);m.Rows.Children.Add(hint);
            return;
        }
        if(page>0){
            m.Reset(home);m.Add("\uE72B",page==1?"远端分辨率":"远端缩放",home,"",false,false,true,true);
            m.Line();
            if(page==1){
                m.Add("\uE740","动态调整远端分辨率",()=>Change("自动",P.Scale),"",P.Resolution=="自动");
                foreach(var size in new[]{"1280 × 720","1600 × 900","1920 × 1080","2560 × 1440","3440 × 1440","3840 × 2160"}){
                    var dims=Profile.Size(size);bool current=P.Resolution!="自动"&&stableWidth==dims[0]&&stableHeight==dims[1];
                    m.Add("\uE7F4",size,()=>Change(size,P.Scale),"",current);
                }
            }else foreach(var n in new[]{0,100,125,150,175,200,225,250,300})m.Add("\uE8A3",n==0?"跟随系统":n+"%",()=>Change(P.Resolution,n),"",P.Scale==n);
            return;
        }
        m.Reset();
        m.Add(full?"\uE73F":"\uE740",full?"退出全屏":"进入全屏",()=>SetFull(!full),"Ctrl+Alt+Break");
        m.Line();
        if(plan!=null){
            m.Add("\uE7F4","屏幕布局",()=>BuildMenu(m,4,canChange),singleFallback?"远端布局不同":plan.Screens.Length+" 块 · "+plan.Bounds.Width+" × "+plan.Bounds.Height,false,true,true,true);
        }else{
        m.Add("\uE9A6","仅缩放画面",LockCurrent,"保持布局",P.Resolution!="自动",false,canChange);
        string value=P.Resolution=="自动"?"动态":stableWidth+" × "+stableHeight;
        m.Add("\uE7F4","分辨率",()=>BuildMenu(m,1,canChange),value,false,true,canChange,true);
        m.Add("\uE8A3","缩放",()=>BuildMenu(m,2,canChange),P.Scale==0?"跟随系统":P.Scale+"%",false,true,canChange,true);
        }
        m.Add("\uE91B","画质",()=>BuildMenu(m,3,canChange),initialQuality==P.Quality?Profile.Modes[P.Quality]:"下次 · "+Profile.Modes[P.Quality],false,true,canChange,true);
        m.Line();
        m.Add("\uE7F4","多显示器",delegate{
            if(MessageBox.Show(this,"更换显示器需要重新连接。断开当前会话并返回显示设置？","多显示器",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            ending=true;Close();parent.Expand(true);parent.Switch(1);
        },"重新连接",false,true);
    }
    public void SetFull(bool value){
        if(ending||full==value)return;
        if(value&&plan!=null&&!testing&&(singleFallback||plan.Topology!=Profile.Layout())){
            MessageBox.Show(this,"当前布局与连接时不同，请重新选择显示器并连接。","多屏布局");return;
        }
        if(activeMenu!=null)activeMenu.Close();
        full=value;
        if(full){
            prevState=WindowState;saved=prevState==WindowState.Normal?new Rect(Left,Top,ActualWidth,ActualHeight):RestoreBounds;
            var handle=new WindowInteropHelper(this).Handle;var screen=Forms.Screen.FromHandle(handle);
            int target=P.SingleScreen();if(target>=0)screen=Forms.Screen.AllScreens[target];
            WindowState=WindowState.Normal;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            var r=plan==null?screen.Bounds:plan.Bounds;
            SetWindowPos(handle,IntPtr.Zero,r.Left,r.Top,r.Width,r.Height,0x24);
            if(plan!=null){
                // WM_DPICHANGED may have applied a suggested rectangle on the first move.
                SetWindowPos(handle,IntPtr.Zero,r.Left,r.Top,r.Width,r.Height,0x24);
                plan.Clip(handle,true);
            }
            inner.Children.Remove(bar);bar.CornerRadius=new CornerRadius(11);bar.BorderThickness=new Thickness(1);
            floating=new Window{Owner=this,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,ShowInTaskbar=false,ShowActivated=false,Background=Brushes.Transparent,Content=bar,Height=44,Width=Math.Min(780,Math.Max(430,ActualWidth-30)),Opacity=testing?0:.97};
            pin.Visibility=Visibility.Visible;expand.Content=Ui.Glyph("\uE73F",15);
            UpdateLayout();PlaceBar();floating.Show();PlaceBar();lastOver=DateTime.Now;timer.Start();
        }else{
            if(plan!=null)plan.Clip(new WindowInteropHelper(this).Handle,false);
            timer.Stop();floating.Content=null;floating.Close();floating=null;
            pin.Visibility=Visibility.Collapsed;bar.CornerRadius=new CornerRadius(0);bar.BorderThickness=new Thickness(0,0,0,1);inner.Children.Insert(0,bar);
            expand.Content=Ui.Glyph("\uE740",15);WindowStyle=WindowStyle.SingleBorderWindow;ResizeMode=ResizeMode.CanResize;
            Left=saved.X;Top=saved.Y;Width=saved.Width;Height=saved.Height;WindowState=prevState;
        }
        if(plan!=null&&ready){
            try{Surface.Client.FullScreen=full;}catch(COMException){if(!logged)throw;}
            FitLocal();
        }
        RefreshDialogThreads();
        Later(RefreshDialogThreads);
        PositionReconnect();
        RestoreRemoteFocus();
        if(ready){SyncSampling();if(!testing)Surface.Focus();QueueResize();}
    }
    void PlaceBar(){
        if(floating==null)return;
        if(plan!=null){
            var handle=new WindowInteropHelper(floating).Handle;Box b;
            if(handle==IntPtr.Zero){
                var at=PointFromScreen(new Point(plan.Primary.Left,plan.Primary.Top));
                floating.Left=Left+at.X;floating.Top=Top+at.Y+7;return;
            }
            if(GetWindowRect(handle,out b)){
                int w=Math.Min(plan.Primary.Width,b.Right-b.Left);
                SetWindowPos(handle,IntPtr.Zero,plan.BarLeft(w,posX),plan.Primary.Top+7,w,b.Bottom-b.Top,0x14);
            }
            return;
        }
        floating.Left=Left+(ActualWidth-floating.Width)*posX;floating.Top=Top+7;
    }
    void AutoHide(){
        if(floating==null||WindowState==WindowState.Minimized)return;
        var p=Forms.Cursor.Position;var mouse=PointFromScreen(new Point(p.X,p.Y));
        bool edge=plan==null?(mouse.Y>=0&&mouse.Y<=9&&mouse.X>=0&&mouse.X<ActualWidth):
            (p.Y>=plan.Primary.Top&&p.Y<plan.Primary.Top+14&&p.X>=plan.Primary.Left&&p.X<plan.Primary.Right);
        if(edge||floating.IsMouseOver||menuOpen||pinned)lastOver=DateTime.Now;
        bool visible=(DateTime.Now-lastOver).TotalSeconds<2.3;
        if(visible&&!floating.IsVisible){PlaceBar();floating.Show();}
        else if(!visible&&floating.IsVisible){floating.Hide();if(IsActive)Surface.Focus();}
    }
}
}
