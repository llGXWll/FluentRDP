using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Text;
using System.Linq;
namespace FluentDesk {
public static class Checks {
    static int count;
    static void Check(bool ok,string id){if(!ok)throw new Exception(id);count++;}
    static void Flush(){Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));}
    static void Shot(Window w,string id){
        w.UpdateLayout();Flush();w.UpdateLayout();
        var b=new RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth*1.5),(int)Math.Ceiling(w.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);
        var body=(FrameworkElement)w.Content;var fill=body as System.Windows.Controls.Panel;if(fill!=null)fill.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty,"Back");Flush();b=new RenderTargetBitmap((int)Math.Ceiling(body.ActualWidth*1.5),(int)Math.Ceiling(body.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);b.Render(body);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));
        using(var f=File.Create("preview-"+id+".png"))enc.Save(f);
    }
    static void Snapshot(FrameworkElement content,string id,double width){
        var win=new Window{Content=content,ShowInTaskbar=false,Opacity=0,ShowActivated=false,Width=width,ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,SizeToContent=SizeToContent.Height};
        win.Show();Flush();Shot(win,id);win.Content=null;win.Close();Flush();
    }
    static void Click(System.Windows.Controls.Primitives.ButtonBase button){
        var pt=new Point(button.ActualWidth*.5,button.ActualHeight*.5);
        Check(button.IsEnabled&&button.InputHitTest(pt)!=null,"button center is interactive: "+button.Tag);
        button.GetType().GetMethod("OnClick",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(button,null);Flush();
    }
    static void CheckCover(Session session,string stage){
        var cover=session.LoginCover;
        var parent=cover.Parent;
        Check(cover.Visible&&cover.IsHandleCreated&&parent.GetChildAtPoint(new System.Drawing.Point(2,2))==cover,"native cover in front: "+stage);
        Check(cover.Bounds==parent.ClientRectangle&&session.Surface.Bounds==cover.Bounds&&cover.Width>1&&cover.Height>1,"full area: "+stage);
        using(var bitmap=new System.Drawing.Bitmap(cover.Width,cover.Height)){
            using(var g=System.Drawing.Graphics.FromImage(bitmap))g.Clear(System.Drawing.Color.Black);
            cover.DrawToBitmap(bitmap,cover.ClientRectangle);
            bool white=true;
            for(int y=0;y<bitmap.Height;y+=13)for(int x=0;x<bitmap.Width;x+=13)if(bitmap.GetPixel(x,y).ToArgb()!=System.Drawing.Color.White.ToArgb())white=false;
            Check(white&&cover.Text==""&&cover.Controls.Count==0,"solid white without text: "+stage);
            var viewport=(System.Windows.Controls.Grid)typeof(Session).GetField("viewport",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(session);
            var host=(System.Windows.Forms.Integration.WindowsFormsHost)viewport.Children[0];
            Check(session.Background==Brushes.White&&viewport.Background==Brushes.White&&host.Background==Brushes.White&&parent.BackColor==System.Drawing.Color.White,"white margins: "+stage);
        }
    }
    public static int Go(){
        Application.Current.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        Settings.Folder=Path.Combine(Environment.CurrentDirectory,"qa-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Settings.Folder);
        var p=new Profile();p.User="Studio";
        p.ParseHost("2001:db8::1234",3389);Check(p.Host=="2001:db8::1234"&&p.Port==3389,"IPv6 default");Check(p.Export().Contains("full address:s:[2001:db8::1234]\r\n"),"standard v6 export");
        p.ParseHost("[2001:db8::1234]:43389",3389); Check(p.Endpoint=="[2001:db8::1234]:43389","custom v6 port");
        p.Display=2;p.Monitors="2,1";p.Resolution="2560 × 1440";p.Scale=125;
        string f=Path.Combine(Settings.Folder,"test.rdp");File.WriteAllText(f,p.Export(),Encoding.Unicode);
        var back=Profile.Import(f);Check(back.Host==p.Host&&back.Port==p.Port&&back.Monitors=="2,1"&&back.User=="Studio","read/write v6 multimon");
        p.Display=0;File.WriteAllText(f,p.Export(),Encoding.Unicode);Check(Profile.Import(f).Resolution==p.Resolution,"fixed size");
        foreach(string x in new[]{"","server:0","studio:70000","bad name","[1234:5","file:///path","hello\r\nredirectdrives:i:1","host:abc"}){
            bool rejected=false;try{p.ParseHost(x,3389);}catch(FormatException){rejected=true;}Check(rejected,"invalid input: "+x);
        }
        p.ParseHost("192.0.2.5:4300",3389);Check(p.Port==4300&&p.Host=="192.0.2.5","v4");
        p.ParseHost("studio.example.com",3389);p.Scale=0;p.Resolution="自动";p.Monitors="";p.Clipboard=false;
        File.WriteAllText(f,"full address:s:studio.example.com\r\npassword 51:b:dummy\r\nalternate shell:s:invalid\r\nredirectdrives:i:1\r\n",Encoding.Unicode);
        var safe=Profile.Import(f).Export();Check(!safe.Contains("dummy")&&!safe.Contains("invalid")&&!safe.Contains("redirectdrives:i:1"),"import restrictions");
        Settings.Remember(p);Settings.Remember(p);Settings.Recent.Clear();Settings.Load();Check(Settings.Recent.Count==1&&Settings.Recent[0].Host==p.Host,"history");
        Check(new Profile{Fast=false}.Quality==3&&new Profile().Quality==0,"upgrade legacy modes");
        for(int i=0;i<4;i++){
            var preset=p.Copy();preset.Quality=i;
            var export=preset.Export();File.WriteAllText(f,export,Encoding.Unicode);
            Check(Profile.Import(f).Quality==i&&export.Contains("session bpp:i:"+preset.ColorBits+"\r\n"),"RDP quality round-trip "+i);
            Check(export.Contains("networkautodetect:i:"+(i<=1?1:0)),"network preset "+i);
            if(i!=0)Check(export.Contains("allow font smoothing:i:"+(i==3?0:1))&&export.Contains("disable wallpaper:i:"+(i==1?0:1)),"effects "+i);
        }
        var l=new Launcher();l.W.ShowInTaskbar=false;l.W.ShowActivated=false;l.W.Opacity=0;l.W.Show();Flush();
        Ui.Theme(false);Shot(l.W,"main");
        Check(l.Collect().Host==p.Host&&l.Collect().Resolution=="保持布局","old auto becomes safe default");
        var localKeys=p.Copy();localKeys.RemoteKeys=false;
        Settings.Remember(localKeys);Settings.Recent.Clear();Settings.Load();
        Check(!Settings.Recent[0].RemoteKeys,"local keys persisted");
        Settings.Remember(p);Settings.Recent.Clear();Settings.Load();
        Check(Settings.Recent[0].RemoteKeys,"remote keys persisted");
        Check(Profile.Import(f).RemoteKeys,"RDP import keyboardhook remote");
        var savedHistory=Settings.Recent;
        Settings.Recent=new System.Collections.Generic.List<Profile>();
        var emptyMenu=l.HistoryMenu();
        var entries=emptyMenu.Rows.Children.OfType<System.Windows.Controls.Button>().Select(b=>(string)b.Tag).ToArray();
        Check(entries.SequenceEqual(new[]{"暂无连接记录","打开 .rdp 文件…"}),"empty history offers only manual import");
        var menuVisual=(System.Windows.Controls.Grid)emptyMenu.Card.Parent;
        emptyMenu.ReleasePreview();Snapshot(menuVisual,"history",emptyMenu.Card.Width+26);
        Settings.Recent=savedHistory;
        var recentMenu=l.HistoryMenu();
        var actions=recentMenu.Rows.Children.OfType<System.Windows.Controls.Button>().ToArray();
        Check(actions.Length==2&&(string)actions[0].Tag==p.Endpoint,"history only lists saved destinations");
        recentMenu.ReleasePreview();
        l.Expand(true);l.Switch(1);Shot(l.W,"display");
        var qualityBox=(System.Windows.Controls.ComboBox)typeof(Launcher).GetField("perf",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(l);
        Check(qualityBox.IsVisible&&qualityBox.Items.Count==4,"quality in Display");
        qualityBox.SelectedIndex=2;
        l.Switch(3);Flush();
        Check(!qualityBox.IsVisible&&qualityBox.Parent==null&&l.Collect().Quality==2,"Experience has no duplicate quality setting");
        Shot(l.W,"experience-default");
        l.Switch(1);Flush();Check(qualityBox.IsVisible&&qualityBox.SelectedIndex==2,"return to Display preserves preset");
        qualityBox.SelectedIndex=0;l.Switch(3);Flush();
        var native=(System.Windows.Controls.CheckBox)typeof(Launcher).GetField("native",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(l);
        var box=(FrameworkElement)native.Template.FindName("Box",native);
        var center=box.TranslatePoint(new Point(box.ActualWidth/2,box.ActualHeight/2),native);
        Check(native.InputHitTest(center)!=null,"checkbox interior hit");
        Check(native.InputHitTest(new Point(70,13))!=null,"checkbox label hit");
        Click(native);Check(l.Collect().SystemClient&&((System.Windows.Controls.TextBlock)l.W.FindName("Route")).Text.StartsWith("系统"),"native on");
        Shot(l.W,"experience");Click(native);Check(!l.Collect().SystemClient,"native off");
        l.Switch(2);Flush();Shot(l.W,"keys");
        Check(l.keyboard.IsVisible&&l.Collect().RemoteKeys,"remote shortcut default");
        l.keyboard.SelectedIndex=1;Check(!l.Collect().RemoteKeys,"local shortcut selection");
        l.keyboard.SelectedIndex=0;l.Switch(3);Flush();l.Switch(0);Flush();
        p.Resolution="保持布局";p.Display=2;p.Monitors="0";l.Fill(p);l.Switch(1);Shot(l.W,"monitors");
        Check(l.Collect().Monitors=="0","display selection");l.Switch(1);Flush();
        var group=(System.Windows.Controls.StackPanel)((System.Windows.Controls.Border)((System.Windows.Controls.StackPanel)l.W.FindName("Panel")).Children[4]).Child;
        var tile=(System.Windows.Controls.Button)((System.Windows.Controls.WrapPanel)group.Children[0]).Children[0];Click(tile);
        bool empty=false;try{l.Collect();}catch(FormatException){empty=true;}Check(empty,"monitor deselect");
        group=(System.Windows.Controls.StackPanel)((System.Windows.Controls.Border)((System.Windows.Controls.StackPanel)l.W.FindName("Panel")).Children[4]).Child;
        Click((System.Windows.Controls.Button)((System.Windows.Controls.WrapPanel)group.Children[0]).Children[0]);Check(l.Collect().Monitors=="0","monitor reselect");
        p.Display=0;p.Monitors="";p.Resolution="保持布局";l.Fill(p);l.Expand(false);
        Ui.Theme(true);Shot(l.W,"dark");Ui.Theme(false);
        p.ParseHost("2001:db8::1",3389);
        var s=new Session(l,p,true);s.ShowActivated=false;s.ShowInTaskbar=false;s.Opacity=0;s.Show();Flush();
        if(s.TestFailure!=null)throw new Exception("ActiveX setup",s.TestFailure);
        var c=s.Surface.Client;Check(c.Connected==0&&c.Server==p.Host,"control loaded, offline");
        Check(c.AdvancedSettings9.EnableWindowsKey!=0,"Windows key enabled");
        Check(c.SecuredSettingsEnabled!=0&&c.SecuredSettings3.KeyboardHookMode==1,"windowed Windows shortcuts on remote");
        File.WriteAllText("network-test.txt","Max ARC attempts: "+c.AdvancedSettings9.MaxReconnectAttempts+"; ARC: "+c.AdvancedSettings9.EnableAutoReconnect);
        Check(c.AdvancedSettings9.EnableAutoReconnect,"automatic recovery still enabled");
        CheckCover(s,"window");
        Check(string.IsNullOrWhiteSpace(c.ConnectingText)&&string.IsNullOrWhiteSpace(c.DisconnectedText),"empty ActiveX status strings");
        Check(c.AdvancedSettings9.RDPPort==3389&&c.AdvancedSettings9.AuthenticationLevel==2,"port and certificate");
        Check(c.AdvancedSettings9.EnableCredSspSupport&&!c.AdvancedSettings9.RedirectDrives,"NLA / drives");
        Check(c.DesktopWidth>0&&c.DesktopHeight>0,"desktop dimensions");
        Check(!s.Surface.Security.AllowCredentialSaving&&!s.Surface.Security.PromptForCredsOnClient,"typed login overrides Windows account chooser");
        Check(!s.Surface.Security.PromptForCredentials&&!s.Surface.Security.AllowPromptingForCredentials,"no second account selection");
        Check(c.UserName=="Studio"&&string.IsNullOrEmpty(c.Domain),"plain user");
        Check(c is IPasswordSink,"windows credential input API");
        var sample=System.Runtime.InteropServices.Marshal.StringToBSTR("offline-example");
        try{((IPasswordSink)c).SetClearTextPassword(sample);}
        finally{System.Runtime.InteropServices.Marshal.ZeroFreeBSTR(sample);}
        Check(c.Connected==0&&c.UserName=="Studio","synthetic password keeps account without connecting");
        s.Surface.Security.ResetPassword();
        var dlg=new Login(l,p);dlg.ShowActivated=false;dlg.Opacity=0;dlg.Show();Flush();
        Check(dlg.account.Text==p.User&&dlg.target.Text==p.Endpoint&&!dlg.submit.IsEnabled,"fixed account, empty password");
        Shot(dlg,"login");dlg.Close();Flush();
        Login.ApplyName(c,@"PC\Example");Check(c.Domain=="PC"&&c.UserName=="Example","host qualified user");
        Login.ApplyName(c,"test@example.com");Check(c.UserName=="test@example.com"&&string.IsNullOrEmpty(c.Domain),"UPN, no stale domain");
        Login.ApplyName(c,@".\Example");Check(c.Domain=="."&&c.UserName=="Example","local account");
        Login.ApplyName(c,@"MicrosoftAccount\test@example.com");Check(c.Domain=="MicrosoftAccount"&&c.UserName=="test@example.com","explicit MicrosoftAccount");
        Check(!Profile.Multi(2,1,1)&&!Profile.Multi(1,0,1)&&!Profile.Multi(2,1,3),"single screen remains embedded");
        Check(Profile.Multi(2,2,3)&&Profile.Multi(1,0,2),"multi display is recognized independently of system mode");
        Check(!c.AdvancedSettings9.DisplayConnectionBar&&c.AdvancedSettings9.ContainerHandledFullScreen!=0,"no system bar. Actual values "+c.AdvancedSettings9.DisplayConnectionBar+" / "+c.AdvancedSettings9.ContainerHandledFullScreen);
        s.SetFull(true);Flush();Check(s.BarWindow!=null&&s.BarWindow.IsVisible&&s.WindowStyle==WindowStyle.None,"fullscreen toolbar");
        CheckCover(s,"fullscreen");
        Shot(s.BarWindow,"bar");
        Click(s.DisplayButton);
        var alive=(Flyout)typeof(Session).GetField("activeMenu",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(s);
        Check(alive!=null&&alive.IsOpen&&alive.Card.IsVisible,"popup is visible on live toolbar");
        alive.Close();Flush();
        Check(!alive.IsOpen,"popup closed");
        Click(s.FileButton);
        var files=(Flyout)typeof(Session).GetField("activeMenu",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(s);
        Check(files!=null&&files.IsOpen&&files.Rows.Children.OfType<System.Windows.Controls.Button>().All(b=>!b.IsEnabled),"no transfer before login");
        files.Close();Flush();
        var fileMenu=new Flyout(l.W,325);
        s.BuildFileMenu(fileMenu,true,false);
        Check(fileMenu.Rows.Children.OfType<System.Windows.Controls.Button>().All(b=>!b.IsEnabled),"no clipboard sharing");
        s.BuildFileMenu(fileMenu,true,true);
        Check(fileMenu.Rows.Children.OfType<System.Windows.Controls.Button>().Count(b=>b.IsEnabled)==3,"three file actions");
        var fileGrid=(FrameworkElement)fileMenu.Card.Parent;fileMenu.ReleasePreview();
        Snapshot(fileGrid,"files",351);
        string samplePath=Path.Combine(Settings.Folder,"中文 文件.txt");File.WriteAllText(samplePath,"sample");
        var paths=Session.TransferList(new[]{samplePath,Settings.Folder});
        Check(paths.Count==2&&paths[0]==samplePath&&paths[1]==Settings.Folder,"file and folder paths");
        var data=new DataObject();data.SetFileDropList(paths);
        Check(data.GetFileDropList().Count==2,"Windows file drop format");
        foreach(string invalid in new[]{Path.GetPathRoot(samplePath),samplePath+".missing"}){
            bool rejected=false;try{Session.TransferList(new[]{invalid});}catch(IOException){rejected=true;}
            Check(rejected,"reject missing and drive root");
        }
        var fly=new Flyout(l.W,325);s.BuildMenu(fly,0,true);
        var displayed=(System.Windows.Controls.Grid)fly.Card.Parent;fly.ReleasePreview();
        var hostWindow=new Window{Content=displayed,ShowInTaskbar=false,Opacity=0,ShowActivated=false,ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,SizeToContent=SizeToContent.WidthAndHeight};
        hostWindow.Show();Flush();Check(displayed.ActualWidth>=350,"flyout fits in host");Shot(hostWindow,"menu");
        Func<string,System.Windows.Controls.Button> item=label=>fly.Rows.Children.OfType<System.Windows.Controls.Button>().First(btn=>(string)btn.Tag==label);
        var monitorIcon=((System.Windows.Controls.DockPanel)item("多显示器").Content).Children[1] as System.Windows.Controls.TextBlock;
        Check(monitorIcon!=null&&monitorIcon.Text.Length==1,"single monitor glyph");
        Click(item("画质"));Check(fly.Back!=null&&fly.Rows.Children.OfType<System.Windows.Controls.Button>().Count()==5,"four quality presets");
        Shot(hostWindow,"quality");
        int beforeScale=p.Scale;string beforeResolution=p.Resolution;int beforeEffects=c.AdvancedSettings9.PerformanceFlags;
        Click(item("高清优先"));Settings.Recent.Clear();Settings.Load();
        Check(Settings.Recent[0].Quality==1&&l.Collect().Quality==1&&p.Quality==1,"quality choice saved");
        Check(p.Scale==beforeScale&&p.Resolution==beforeResolution&&c.AdvancedSettings9.PerformanceFlags==beforeEffects,"live session untouched");
        Click(item("自动"));Click(item("画质"));
        Click(fly.Rows.Children.OfType<System.Windows.Controls.Button>().First(btn=>(string)btn.Tag=="分辨率"));
        Check(fly.Back!=null&&fly.Rows.Children.Count==9,"resolution panel");
        Click(fly.Rows.Children.OfType<System.Windows.Controls.Button>().First());Check(fly.Back==null,"flyout back");
        Click(fly.Rows.Children.OfType<System.Windows.Controls.Button>().First(btn=>(string)btn.Tag=="缩放"));
        Check(fly.Back!=null&&fly.Rows.Children.Count==11,"scale panel");hostWindow.Content=null;hostWindow.Close();
        s.SetFull(false);Flush();Check(s.BarWindow==null&&s.WindowStyle==WindowStyle.SingleBorderWindow,"return window");
        CheckCover(s,"restored");
        s.RevealRemote();Flush();
        Check(s.Background==Brushes.Black,"restore existing post-login background");
        Check(!s.LoginCover.Visible&&s.Surface.Visible&&s.Surface.Parent.GetChildAtPoint(new System.Drawing.Point(2,2),System.Windows.Forms.GetChildAtPointSkip.Invisible)==s.Surface,"remote exposed once login completes");
        RdpInterop.AutoReconnectContinueState arc;
        Check(!s.AfterDisconnect(2308,0),"initial failure is not a dropped session");
        var signedIn=typeof(Session).GetField("logged",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        signedIn.SetValue(s,true);
        s.NetworkState(false);Flush();
        var notice=s.reconnect;
        Check(notice!=null&&notice.IsVisible&&notice.Detail.Text.Contains("等待网络"),"network lost before ARC");
        s.OnRetry(260,1,out arc);Flush();
        Check(arc==RdpInterop.AutoReconnectContinueState.autoReconnectContinueAutomatic,"Windows owns the retry");
        s.OnNetworkRetry(260,false,1,20);Flush();
        Check(s.reconnect==notice&&!notice.Retry.IsEnabled&&notice.Detail.Text.Contains("等待网络"),"offline notice reused");
        Shot(notice,"reconnect");Ui.Theme(true);Flush();Shot(notice,"reconnect-dark");Ui.Theme(false);Flush();
        s.NetworkState(true);s.OnNetworkRetry(260,true,2,20);Flush();
        Check(s.reconnect==notice&&notice.Counter.Text.StartsWith("第 2 次"),"native counter");
        for(int t=0;t<10;t++)s.TickRetry();
        Check(notice.Retry.Visibility==Visibility.Collapsed,"no competing manual reconnect");
        s.Reconnected();Flush();
        Check(s.reconnect==null&&!notice.IsVisible&&s.IsVisible,"closed on success");
        foreach(int reason in new[]{0,1,2,3,2310,1798,2056,1030})
            Check(!s.AfterDisconnect(reason,0),"no retry after final reason "+reason);
        foreach(int ex in new[]{1,2,5,7,10,11,12,25,768})
            Check(!s.AfterDisconnect(2308,ex),"no retry after final extended reason "+ex);
        s.NetworkState(false);Flush();
        Check(s.AfterDisconnect(2308,0),"fallback on socket close");
        for(int i=0;i<70;i++)s.TickRetry();
        Check(s.reconnect.Detail.Text.Contains("等待网络")&&s.reconnect.Counter.Text.StartsWith("第 1 次"),"offline retry budget preserved");
        s.NetworkState(true);Flush();
        Check(s.reconnect.Retry.IsEnabled,"retry now after transport termination");
        s.TickRetry();
        Check(!s.reconnect.Retry.IsEnabled,"automatic resume after network return");
        for(int i=1;i<5;i++){
            Check(s.AfterDisconnect(516,0),"retry transport "+i);
            Flush();Click(s.reconnect.Retry);
        }
        Check(!s.AfterDisconnect(516,0),"fallback bounded");
        s.Reconnected();Flush();
        Check(s.AfterDisconnect(1028,0),"new outage has fresh retry budget");
        s.Reconnected();Flush();
        s.OnRetry(260,1,out arc);Flush();Click(s.reconnect.CancelRetry);
        Check(!s.IsVisible&&s.reconnect==null,"cancel stops session");
        s.OnRetry(260,2,out arc);Flush();
        Check(arc==RdpInterop.AutoReconnectContinueState.autoReconnectContinueStop&&s.reconnect==null,"ignore late retries");
        p.ParseHost("[2001:db8::e]:4789",3389);p.Full=true;p.User=@"WORK\Demo";p.Resolution="1920 × 1080";p.Scale=150;
        l.Fill(p);l.Expand(true);l.Switch(1);Flush();
        var q=l.Collect();
        Check(q.Port==4789&&q.Host==p.Host&&q.Scale==150&&q.Resolution==p.Resolution,"expanded profile");
        var s2=new Session(l,p,true);s2.ShowInTaskbar=false;s2.ShowActivated=false;s2.Opacity=0;s2.Show();Flush();
        if(s2.TestFailure!=null)throw new Exception("second session",s2.TestFailure);
        Check(s2.Surface.Client.AdvancedSettings9.RDPPort==4789&&s2.Surface.Client.Server=="2001:db8::e","control raw IPv6 port");
        Check(s2.Surface.Client.DesktopWidth==1920&&s2.Surface.Client.DesktopHeight==1080,"control fixed size");
        Check(s2.Surface.Client.Domain=="WORK"&&s2.Surface.Client.UserName=="Demo","domain split");
        Check(s2.BarWindow!=null,"start fullscreen");
        Check(s2.Surface.Client.SecuredSettings3.KeyboardHookMode==1,"fullscreen Windows shortcuts on remote");
        s2.WindowState=WindowState.Minimized;Flush();
        s2.OnRetry(260,1,out arc);Flush();
        Check(s2.reconnect!=null&&!s2.reconnect.IsVisible,"minimized session stays minimized");
        s2.WindowState=WindowState.Normal;Flush();
        var fullNotice=s2.reconnect;
        Check(fullNotice.IsVisible&&fullNotice.Owner==s2&&s2.BarWindow!=null,"show reconnect on restore in fullscreen");
        s2.Close();Flush();
        Check(s2.reconnect==null&&!fullNotice.IsVisible,"close with owner");
        p.User="";p.Display=2;p.Monitors="0";p.Full=false;p.RemoteKeys=false;
        var s3=new Session(l,p,true);s3.ShowActivated=false;s3.ShowInTaskbar=false;s3.Opacity=0;s3.Show();Flush();
        if(s3.TestFailure!=null)throw new Exception("selected screen",s3.TestFailure);
        Check(!p.UseSystem&&s3.BarWindow!=null&&s3.BarWindow.IsVisible,"selection 0: app toolbar even if Full unset");
        CheckCover(s3,"system account prompt");
        Check(s3.Surface.Client.SecuredSettings3.KeyboardHookMode==0,"Windows keys opt-out");
        File.WriteAllText(f,p.Export(),Encoding.Unicode);
        Check(!Profile.Import(f).RemoteKeys,"keyboardhook override round trip");
        p.RemoteKeys=true;
        Check(s3.Surface.Security.PromptForCredsOnClient&&s3.Surface.Security.AllowPromptingForCredentials,"empty username delegates to Windows");
        s3.OnRetry(260,1,out arc);Flush();
        s3.reconnect.Close();Flush();
        Check(!s3.IsVisible&&s3.reconnect==null,"close reconnect window cancels retry");
        p.User="LocalDemo";p.SystemClient=false;
        l.Fill(p);Flush();Check(!l.Collect().UseSystem,"saved selection auto-migrated");
        p.SystemClient=true;Check(p.UseSystem,"system override");
        File.WriteAllText(f,"full address:s:2001:db8::1234\r\nscreen mode id:i:2\r\nuse multimon:i:1\r\ndesktopwidth:i:2560\r\ndesktopheight:i:1600\r\n",Encoding.Unicode);
        l.Open(f);Flush();Check(l.Collect().Host=="2001:db8::1234"&&l.Collect().Display==1,"raw IPv6 RDP import");
        Check(l.Collect().Full&&l.Collect().Port==3389,"raw IPv6 fullscreen");
        l.Switch(0);Flush();
        ((System.Windows.Controls.TextBox)l.W.FindName("User")).Text="InputName";
        l.Open(f);Flush();Check(l.Collect().User=="InputName","reimport same host keeps typed user");
        l.Switch(1);Flush();
        var displaySelector=(System.Windows.Controls.ComboBox)typeof(Launcher).GetField("display",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(l);
        displaySelector.SelectedIndex=0;Flush();
        Check(l.Collect().Resolution=="保持布局"&&l.Collect().Display==0,"switch from native multi-monitor to adaptive");
        var fit=Session.Fit(900,800,1920,1080);Check(fit.Width==900&&Math.Abs(fit.Height-506.25)<.001,"local fit no distortion");
        var fresh=new Profile();fresh.ParseHost("studio.example.com",3389);
        Check(fresh.Resolution=="保持布局"&&fresh.Export().Contains("smart sizing:i:1"),"stable default");
        var stable=new Session(l,fresh,true);stable.ShowActivated=false;stable.ShowInTaskbar=false;stable.Opacity=0;stable.Show();Flush();
        int sw=stable.StableWidth,sh=stable.StableHeight;
        stable.SetFull(true);Flush();
        File.WriteAllText("pixel-test.txt","target "+sw+"x"+sh+" control "+stable.Surface.ClientSize+" SmartSizing="+stable.Surface.Client.AdvancedSettings9.SmartSizing);
        Check(stable.Surface.ClientSize.Width==sw&&stable.Surface.ClientSize.Height==sh,"native fullscreen pixel dimensions");
        Check(!stable.Surface.Client.AdvancedSettings9.SmartSizing,"native fullscreen sampling");
        stable.SetFull(false);Flush();
        Check(stable.Surface.Client.AdvancedSettings9.SmartSizing,"windowed scaling restored");
        stable.Width=740;stable.Height=520;Flush();
        Check(sw>0&&sh>0&&stable.StableWidth==sw&&stable.StableHeight==sh&&stable.Surface.Client.DesktopWidth==sw&&stable.Surface.Client.DesktopHeight==sh,"resize preserves remote size");stable.Close();Flush();
        var launchFull=fresh.Copy();launchFull.Full=true;
        var direct=new Session(l,launchFull,true){Opacity=0,ShowInTaskbar=false,ShowActivated=false};
        direct.Show();Flush();
        Check(direct.TestFailure==null&&direct.Surface.ClientSize.Width==sw&&direct.Surface.ClientSize.Height==sh&&!direct.Surface.Client.AdvancedSettings9.SmartSizing,"direct fullscreen 1:1");
        direct.Close();Flush();
        foreach(int mode in new[]{0,1,2,3}){
            var preset=fresh.Copy();preset.Quality=mode;
            var checkSession=new Session(l,preset,true){Opacity=0,ShowInTaskbar=false,ShowActivated=false};
            checkSession.Show();Flush();if(checkSession.TestFailure!=null)throw checkSession.TestFailure;
            var client=checkSession.Surface.Client;var adv=client.AdvancedSettings9;
            Check(client.ColorDepth==preset.ColorBits&&adv.NetworkConnectionType==preset.ConnectionType,"quality ActiveX "+mode+" "+client.ColorDepth+" / "+adv.NetworkConnectionType);
            File.AppendAllText("graphics-test.txt",mode+" hardware request="+checkSession.Surface.hardwareRequested+" URCP request="+checkSession.Surface.urcpRequested+Environment.NewLine);
            Check(preset.Adaptive==(mode<=1)&&(mode>1||adv.NetworkConnectionType==7),"bandwidth "+mode);
            if(mode!=0)Check(adv.PerformanceFlags==preset.Effects,"effects ActiveX "+mode+" "+adv.PerformanceFlags);
            checkSession.Close();Flush();
        }
        var displays=new[]{new System.Drawing.Rectangle(0,0,1920,1080),new System.Drawing.Rectangle(-1280,0,1280,1024),new System.Drawing.Rectangle(0,-1200,1920,1200)};
        var allScreens=new MonitorPlan(displays,0,null,Profile.Layout());
        Check(allScreens.Bounds==new System.Drawing.Rectangle(-1280,-1200,3200,2280)&&allScreens.Primary==displays[0],"L shaped monitor union and primary");
        Check(allScreens.BarLeft(900,.5)==510,"primary screen toolbar centered");
        var two=new MonitorPlan(displays,0,new[]{1,0},Profile.Layout());
        Check(two.Primary==displays[1]&&two.Bounds.Width==3200&&two.Selection=="1,0","selected monitor order");
        Check(two.BarLeft(780,0)==-1280&&two.BarLeft(780,1)==-780,"toolbar entirely on selected left screen");
        Check(Profile.Adjacent(displays[0],displays[1])&&Profile.Adjacent(displays[0],displays[2])&&!Profile.Adjacent(displays[1],displays[2]),"reject corner-only contact");
        var vertical=new MonitorPlan(displays,0,new[]{2,0},Profile.Layout());
        Check(vertical.Bounds.Top==-1200&&vertical.Bounds.Height==2280&&vertical.Primary==displays[2],"vertical monitors");
        bool tooLarge=false;try{new MonitorPlan(new[]{new System.Drawing.Rectangle(0,0,5200,1080),new System.Drawing.Rectangle(5200,0,4000,1080)},0,null,"");}catch(InvalidOperationException){tooLarge=true;}
        Check(tooLarge,"monitor width limit");
        foreach(var layout in new[]{allScreens,two}){
            var mp=new Profile{Host="studio.example.com",User="Studio",Display=layout.Selection==null?1:2,Monitors=layout.Selection??"",Resolution="自动",DynamicOptIn=true,Quality=1};
            Check(!mp.UseSystem,"embedded route for multi");
            var ms=new Session(l,mp,true,layout){Opacity=0,ShowActivated=false,ShowInTaskbar=false};
            ms.Show();Flush();if(ms.TestFailure!=null)throw new Exception("multi setup",ms.TestFailure);
            var client=ms.Surface.Client;
            Check(ms.Surface.Security.UseMultimon&&client.Connected==0&&client.UserName=="Studio","real multimon flag and embedded login");
            Check(ms.BarWindow!=null&&client.AdvancedSettings9.ContainerHandledFullScreen!=0&&!client.AdvancedSettings9.DisplayConnectionBar,"app handles multi toolbar");
            Check(ms.StableWidth==layout.Bounds.Width&&ms.StableHeight==layout.Bounds.Height&&client.DesktopWidth==layout.Bounds.Width&&client.DesktopHeight==layout.Bounds.Height,"multi desktop dimensions");
            var menu=new Flyout(l.W,325);ms.BuildMenu(menu,0,true);
            var labels=menu.Rows.Children.OfType<System.Windows.Controls.Button>().Select(b=>(string)b.Tag).ToArray();
            Check(labels.Contains("屏幕布局")&&labels.Contains("画质")&&!labels.Contains("分辨率")&&!labels.Contains("缩放"),"keep multi geometry during quality changes");
            var body=(System.Windows.Controls.Grid)menu.Card.Parent;menu.ReleasePreview();
            if(layout.Selection!=null){
                var preview=new Window{Content=body,ShowInTaskbar=false,Opacity=0,ShowActivated=false,ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,SizeToContent=SizeToContent.WidthAndHeight};
                preview.Show();Flush();Shot(preview,"multi-menu");
                Click(menu.Rows.Children.OfType<System.Windows.Controls.Button>().First(b=>(string)b.Tag=="屏幕布局"));
                Check(menu.Rows.Children.OfType<System.Windows.Controls.DockPanel>().Count()==2,"two monitor layout rows");
                Shot(preview,"multi-layout");
                Click(menu.Rows.Children.OfType<System.Windows.Controls.Button>().First());
                Check(menu.Back==null,"multi menu back");preview.Content=null;preview.Close();Flush();
            }
            ms.SetFull(false);Flush();ms.Width=780;ms.Height=540;Flush();
            Check(ms.BarWindow==null&&ms.Surface.Security.UseMultimon&&client.DesktopWidth==layout.Bounds.Width,"windowed multi remains stable");
            ms.SetFull(true);Flush();Check(ms.BarWindow!=null&&ms.Surface.Security.UseMultimon,"return multi full");
            ms.OnRetry(260,1,out arc);Flush();
            Check(ms.reconnect!=null&&ms.reconnect.IsVisible&&ms.BarWindow!=null,"multi reconnect");
            ms.Reconnected();Flush();
            Check(ms.reconnect==null&&ms.StableWidth==layout.Bounds.Width,"multi reconnect retains layout");
            ms.Close();Flush();
        }
        l.W.Close();Settings.Clear();Application.Current.Shutdown();
        File.WriteAllText("test-ok.txt",count+" tests passed. No network connection.",Encoding.UTF8);
        return 0;
    }
}
}

