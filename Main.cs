using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Markup;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using System.Globalization;
[assembly:AssemblyTitle("FluentRDP")]
[assembly:AssemblyDescription("Windows 远程桌面客户端")]
[assembly:AssemblyVersion("1.4.9.0")]
namespace FluentDesk {
public static class Entry {
    [STAThread] public static int Main(string[] args){
        AppDomain.CurrentDomain.AssemblyResolve+=(o,e)=>{
          if(new AssemblyName(e.Name).Name!="RdpInterop")return null;
          using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("RdpInterop.dll"))
          using(var b=new MemoryStream()){s.CopyTo(b);return Assembly.Load(b.ToArray());}
        };
        return Run(args);
    }
    static int Run(string[] args){
        bool test=args.Length==1 && args[0]=="--self-test";
        try{
            var app=new Application();app.ShutdownMode=ShutdownMode.OnMainWindowClose;
            if(test)return Checks.Go();
            Settings.Load();
            var main=new Launcher();
            if(args.Length==1)main.Open(args[0]);
            app.Run(main.W);return 0;
        }catch(Exception e){
            if(test){File.WriteAllText("test-error.txt",e.ToString());return 1;}
            MessageBox.Show(e.GetBaseException().Message,"FluentRDP",MessageBoxButton.OK,MessageBoxImage.Error);return 1;
        }
    }
}
public static class Ui {
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int val,int size);
    public static void Frame(Window w){int n=Dark?1:0;IntPtr h=new WindowInteropHelper(w).Handle;if(h!=IntPtr.Zero){DwmSetWindowAttribute(h,20,ref n,4);n=2;DwmSetWindowAttribute(h,33,ref n,4);}}
    public static BitmapImage Icon(){
        var b=new BitmapImage();using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("App.png")){
        b.BeginInit();b.StreamSource=s;b.CacheOption=BitmapCacheOption.OnLoad;b.EndInit();b.Freeze();}return b;
    }
    public static bool Dark;
    public static void Theme(bool? dark=null){
        Dark=dark??((int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0);
        var res=Application.Current.Resources;
        string[] names={"Back","Bar","Card","Ink","Muted","Accent","OnAccent","Edge","Sky1","Sky2","Danger","Hover"};
        var cols=(Dark?"20242E 191E27 2D3442 F5F7FC B9C7DE 78C7FF 072441 495368 1D375F 223052 FFA79C 394A65":"F7F9FD F0F4FA FFFFFF 151923 465267 0067C9 FFFFFF CFD6E2 EBF3FF CFE2FF B51A19 E5F0FF").Split(' ');
        for(int i=0;i<names.Length;i++){Color c=(Color)ColorConverter.ConvertFromString("#"+cols[i]);res[names[i]]=i==8||i==9?(object)c:new SolidColorBrush(c);}
    }
    public static Brush B(string key){return (Brush)Application.Current.Resources[key];}
    public static TextBlock Label(string s,int size=14,string color="Ink"){
        var l=new TextBlock{Text=s,FontSize=size,VerticalAlignment=VerticalAlignment.Center};l.SetResourceReference(TextBlock.ForegroundProperty,color);return l;
    }
    public static TextBlock Glyph(string s,int size=17){
        var t=Label(s,size);t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");return t;
    }
    public static Button Btn(string label,Action action){
        var b=new Button{Content=label};b.Click+=(o,e)=>action();return b;
    }
    public static StackPanel H(){return new StackPanel{Orientation=Orientation.Horizontal};}
    public static Border Row(string glyph,string text,FrameworkElement control){
        var d=new DockPanel();var ic=Glyph(glyph);ic.Margin=new Thickness(1,0,12,0);d.Children.Add(ic);
        control.HorizontalAlignment=HorizontalAlignment.Right;DockPanel.SetDock(control,Dock.Right);d.Children.Add(control);d.Children.Add(Label(text));
        var b=new Border{CornerRadius=new CornerRadius(7),Child=d,Padding=new Thickness(14,9,11,9),BorderThickness=new Thickness(1),Margin=new Thickness(0,2,0,2)};
        b.SetResourceReference(Border.BackgroundProperty,"Card");b.SetResourceReference(Border.BorderBrushProperty,"Edge");return b;
    }
    public static ComboBox Choices(params string[] names){var c=new ComboBox{Width=221,ItemsSource=names,SelectedIndex=0};return c;}
    public static CheckBox Check(string text,bool value=false){return new CheckBox{Content=text,IsChecked=value};}
    public static string Err(Exception ex){return ex.GetBaseException().Message;}

}
public sealed class Launcher {
    public Window W;
    T Get<T>(string s) where T:class{return (T)W.FindName(s);}
    TextBox host,user;
    StackPanel general,extra,tabs,panel;
    TextBlock nativeInfo;
    CheckBox remember=Ui.Check("记住地址、用户名和显示设置",true),full=Ui.Check("连接后进入全屏"),clip=Ui.Check("共享剪贴板",true),mic=Ui.Check("使用本地麦克风"),native=Ui.Check("使用系统 MSTSC 打开");
    internal readonly ComboBox keyboard=Ui.Choices("在远程电脑上","在本机上");
    ComboBox resolution=Ui.Choices("仅缩放画面（保持布局）","动态调整远端分辨率","1280 × 720","1600 × 900","1920 × 1080","2560 × 1440","3440 × 1440","3840 × 2160"),
     scale=Ui.Choices("跟随系统","100%","125%","150%","175%","200%","225%","250%","300%"),
     display=Ui.Choices("单显示器","所有显示器","选择显示器"),
     audio=Ui.Choices("在本机播放","在远程电脑播放","不播放声音"),perf=Ui.Choices(Profile.Modes);
    List<int> chosen=new List<int>();
    List<Button> nav=new List<Button>();int tab;bool expanded,loading;
    DispatcherTimer themeTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
    public Launcher(){
        Ui.Theme();
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("View.xaml"))W=(Window)XamlReader.Load(s);
        W.Icon=Ui.Icon();W.MaxHeight=Math.Max(320,SystemParameters.WorkArea.Height-28);
        W.SourceInitialized+=delegate{Ui.Frame(W);};
        themeTimer.Tick+=delegate{
            bool d=(int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0;
            if(d!=Ui.Dark){Ui.Theme(d);Ui.Frame(W);if(expanded)Switch(tab);}
        };themeTimer.Start();
        W.Closed+=delegate{themeTimer.Stop();};
        W.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape){if(expanded)Expand(false);else W.Close();e.Handled=true;} };
        host=Get<TextBox>("Host");user=Get<TextBox>("User");general=Get<StackPanel>("General");extra=Get<StackPanel>("GeneralMore");tabs=Get<StackPanel>("Tabs");panel=Get<StackPanel>("Panel");
        Get<Button>("Cancel").Click+=delegate{W.Close();};
        Get<Button>("Go").Click+=delegate{Connect();};
        Get<Button>("More").Click+=delegate{Expand(!expanded);};
        Get<Button>("History").Click+=delegate{History();};Get<Button>("History").ToolTip="最近连接和打开 .rdp 文件";
        host.TextChanged+=delegate{if(!loading)Status("");};
        W.Loaded+=delegate{host.Focus();host.SelectAll();};
        W.Drop+=(o,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)){var f=(string[])e.Data.GetData(DataFormats.FileDrop);if(f.Length>0)Open(f[0]);}};
        W.PreviewDragOver+=(o,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effects=DragDropEffects.Copy;e.Handled=true;}};
        foreach(string title in new[]{"常规","显示","本地资源","体验"}){
            int index=nav.Count;var b=Ui.Btn(title,()=>Switch(index));
            b.Style=(Style)W.Resources["Plain"];b.Margin=new Thickness(0,0,13,0);b.FontSize=15;
            var line=new Border{CornerRadius=new CornerRadius(1),Height=3,Margin=new Thickness(8,1,8,0)};
            b.Tag=line;nav.Add(b);
            var stack=new StackPanel();stack.Children.Add(b);stack.Children.Add(line);tabs.Children.Add(stack);
        }
        extra.Children.Add(remember);
        var files=Ui.H();files.Margin=new Thickness(0,9,0,5);
        files.Children.Add(Ui.Btn("打开 .rdp",OpenFile));
        var save=Ui.Btn("另存为",SaveFile);save.Margin=new Thickness(8,0,8,0);files.Children.Add(save);
        var forget=Ui.Btn("清空记录",ClearHistory);forget.Style=(Style)W.Resources["Plain"];files.Children.Add(forget);extra.Children.Add(files);
        var note=Ui.Label("内嵌登录使用填写的账号。用户名留空时由 Windows 选择。密码不保存。",12,"Muted");note.Margin=new Thickness(0,7,0,5);extra.Children.Add(note);
        keyboard.ToolTip="选择「在远程电脑上」后，远程画面获得焦点时，窗口和全屏模式都会转发 Windows 快捷键。下次连接生效。";
        clip.ToolTip="允许双向复制文字、文件和文件夹。远端策略可能限制文件传输。";perf.ToolTip="高清优先保留字体平滑和桌面特效，自动检测带宽。均衡保留平滑文字，减少动画。\n流畅优先降低色深并减少特效。实际效果取决于远端策略。";
        resolution.IsEditable=true;resolution.IsTextSearchEnabled=false;
        resolution.ToolTip="选择预设，也可输入宽 × 高，例如 1920 × 1200";
        native.Checked+=delegate{Route();};native.Unchecked+=delegate{Route();};
        display.SelectionChanged+=delegate{
            if(loading||tab!=1||!expanded)return;
            if(display.SelectedIndex==0){resolution.Text="仅缩放画面（保持布局）";Status("");}
            Switch(1);
        };
        if(Settings.Recent.Count>0){try{Fill(Settings.Recent[0]);}catch{Fill(new Profile());}}
    }
    bool RealMulti(){return Profile.Multi(display.SelectedIndex,chosen.Count,Forms.Screen.AllScreens.Length);}
    void Route(){
        var route=Get<TextBlock>("Route");
        bool external=native.IsChecked==true;
        if(nativeInfo!=null)nativeInfo.Text=native.IsChecked==true?"已启用。下次连接使用 Windows 凭据窗口和系统连接栏。":"已关闭。下次连接使用 FluentRDP 登录框和工具栏。";
        route.Text=external?"系统 MSTSC  ·  使用系统登录窗口和连接栏":RealMulti()?"内嵌多屏  ·  FluentRDP 工具栏":"内嵌连接  ·  FluentRDP 工具栏";
        route.SetResourceReference(TextBlock.ForegroundProperty,external?"Muted":"Accent");
    }
    public void Status(string text,bool error=false){
        var b=Get<TextBlock>("Status");b.Text=text;b.Visibility=string.IsNullOrEmpty(text)?Visibility.Collapsed:Visibility.Visible;
        b.SetResourceReference(TextBlock.ForegroundProperty,error?"Danger":"Muted");
    }
    internal Flyout HistoryMenu(){
        var menu=new Flyout(W,Math.Max(320,host.ActualWidth+66));
        if(Settings.Recent.Count==0)menu.Add("\uE81C","暂无连接记录",delegate{},"",false,false,false);
        foreach(Profile p in Settings.Recent)menu.Add("\uE7F4",p.Endpoint,()=>{Fill(p);Status("");},p.User.Length<16?p.User:"");
        menu.Line();
        menu.Add("\uE8DA","打开 .rdp 文件…",OpenFile);
        return menu;
    }
    void History(){
        HistoryMenu().Open((FrameworkElement)host.Parent,delegate{},false);
    }
    void ClearHistory(){
        if(MessageBox.Show(W,"删除 FluentRDP 保存的连接记录？原始 .rdp 文件会保留。","清空记录",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try{Settings.Clear();Fill(new Profile());Status("已清空最近连接。");}catch(Exception e){Status(Ui.Err(e),true);}
    }
    void OpenFile(){
        var d=new OpenFileDialog{Filter="远程桌面配置 (*.rdp)|*.rdp"};
        if(d.ShowDialog(W)==true)Open(d.FileName);
    }
    public void Open(string path){
        try{
            var p=Profile.Import(path);Status("");
            if(string.IsNullOrEmpty(p.User)){
                var prior=new Profile();
                try{prior.ParseHost(host.Text,3389);
                    if(p.Host.Equals(prior.Host,StringComparison.OrdinalIgnoreCase)&&p.Port==prior.Port)p.User=user.Text;
                }catch(FormatException){}
            }
            Fill(p);Expand(true);
            if(p.Display>0){
                Switch(0);Status("已导入连接，请核对账号。默认使用 FluentRDP 内嵌连接。");
            }else Status("已导入基本连接和显示参数。网关、密码、脚本和设备授权未导入，请核对后再连接。");
        }
        catch(Exception e){Status(Ui.Err(e),true);}
    }
    void SaveFile(){
        try{
            var p=Collect();var d=new SaveFileDialog{Filter="远程桌面配置 (*.rdp)|*.rdp",FileName="远程桌面.rdp",DefaultExt=".rdp"};
            if(d.ShowDialog(W)!=true)return;
            if(!d.FileName.EndsWith(".rdp",StringComparison.OrdinalIgnoreCase))throw new FormatException("请保存为 .rdp 文件。");
            File.WriteAllText(d.FileName,p.Export(),System.Text.Encoding.Unicode);Status("已导出连接参数，不包含密码。");
        }catch(Exception e){Status(Ui.Err(e),true);}
    }
    public void Fill(Profile p){
        loading=true;try{
            user.Text=p.User;host.Text=p.Endpoint;clip.IsChecked=p.Clipboard;mic.IsChecked=p.Microphone;
            keyboard.SelectedIndex=p.RemoteKeys?0:1;audio.SelectedIndex=p.Sound;full.IsChecked=p.Full;native.IsChecked=p.SystemClient;
            perf.SelectedIndex=p.Quality;
            resolution.Text=p.Resolution=="自动"?"动态调整远端分辨率":p.Resolution=="保持布局"?"仅缩放画面（保持布局）":p.Resolution;
            int si=scale.Items.IndexOf(p.Scale+"%");scale.SelectedIndex=Math.Max(0,si);
            chosen=Profile.Ids(p.Monitors).ToList();display.SelectedIndex=p.Display;
            if(p.Display==2&&((p.Topology!=""&&p.Topology!=Profile.Layout())||!Profile.Contiguous(chosen.ToArray()))){chosen.Clear();Status("显示器布局有变化，请重新选择显示器。",true);}
        }finally{loading=false;}
        Route();if(expanded)Switch(tab);
    }
    public Profile Collect(){
        var p=new Profile();p.ParseHost(host.Text,3389);p.User=Profile.SafeLine(user.Text);p.VerifyUser();
        p.RemoteKeys=keyboard.SelectedIndex==0;p.Clipboard=clip.IsChecked==true;p.Microphone=mic.IsChecked==true;p.Sound=Math.Max(0,audio.SelectedIndex);
        p.Full=full.IsChecked==true;p.Display=Math.Max(0,display.SelectedIndex);p.Quality=perf.SelectedIndex;
        p.SystemClient=native.IsChecked==true;
        p.Resolution=resolution.Text.Trim()=="动态调整远端分辨率"?"自动":resolution.Text.Trim()=="仅缩放画面（保持布局）"?"保持布局":resolution.Text.Trim();
        p.DynamicOptIn=p.Resolution=="自动";
        int[] size=Profile.Size(p.Resolution);if(size!=null)p.Resolution=size[0]+" × "+size[1];
        p.Scale=scale.SelectedIndex>0?int.Parse(scale.Text.TrimEnd('%')):0;
        if(p.Display==2&&!Profile.Contiguous(chosen.ToArray()))throw new FormatException("请在「显示」选择至少一台显示器。多台显示器需要彼此相邻。");
        p.Monitors=string.Join(",",chosen);p.Topology=Profile.Layout();return p;
    }
    public void Expand(bool on){
        expanded=on;Get<TextBlock>("MoreText").Text=on?"隐藏选项":"显示选项";Get<TextBlock>("Arrow").Text=on?"\uE70E":"\uE70D";
        tabs.Visibility=extra.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        Get<Grid>("Hero").Height=on?88:134;Get<TextBlock>("Heading").FontSize=on?23:30;
        Switch(0);
    }
    void Hint(string text){
        var h=Ui.Label(text,12,"Muted");h.Margin=new Thickness(6,7,4,5);h.TextWrapping=TextWrapping.Wrap;panel.Children.Add(h);
    }
    public void Switch(int index){
        tab=index;Route();
        for(int i=0;i<nav.Count;i++){((Border)nav[i].Tag).Background=i==tab?Ui.B("Accent"):Brushes.Transparent;nav[i].FontWeight=i==tab?FontWeights.SemiBold:FontWeights.Normal;}
        Get<TextBlock>("Sub").Text=(index!=0&&host.Text.Length>0)?host.Text:"输入远程电脑的名称或 IP 地址";
        general.Visibility=index==0?Visibility.Visible:Visibility.Collapsed;panel.Visibility=index!=0?Visibility.Visible:Visibility.Collapsed;
        foreach(var child in panel.Children.OfType<Border>().ToArray()){var dock=child.Child as DockPanel;if(dock!=null)dock.Children.Clear();}
        panel.Children.Clear();
        if(index==1){
            bool multi=RealMulti();resolution.IsEnabled=scale.IsEnabled=!multi;
            panel.Children.Add(Ui.Row("\uE7F4","分辨率",resolution));panel.Children.Add(Ui.Row("\uE8A3","缩放",scale));
            panel.Children.Add(Ui.Row("\uE91B","画质",perf));
            panel.Children.Add(Ui.Row("\uE7F4","多显示器",display));
            if(display.SelectedIndex==2)Screens();
            if(multi)Hint(native.IsChecked==true?"已在「体验」开启系统 MSTSC。取消勾选可使用内嵌多屏。":"跨屏使用本机布局，连接栏在主屏。指定屏幕时，先选远程主屏，再选相邻屏幕。");
            else{full.Margin=new Thickness(5,10,0,3);if(display.SelectedIndex==0)panel.Children.Add(full);
                Hint(display.SelectedIndex==0?"仅缩放画面会保持远端尺寸。动态调整可能使远端桌面图标重新排列。":"选择一块显示器时使用全屏，双击连接栏地址可退出全屏。");}
        }else if(index==2){
            panel.Children.Add(Ui.Row("\uE767","远程音频",audio));clip.Margin=mic.Margin=new Thickness(6,10,0,5);
            panel.Children.Add(Ui.Row("\uE765","Windows 快捷键",keyboard));
            panel.Children.Add(clip);panel.Children.Add(mic);
            Hint("仅对可信的电脑启用共享。默认不映射磁盘、打印机或智能卡。");
        }else if(index==3){
            native.Margin=new Thickness(6,5,0,4);panel.Children.Add(native);
            nativeInfo=Ui.Label("",13,"Muted");nativeInfo.Margin=new Thickness(6,4,8,10);nativeInfo.TextWrapping=TextWrapping.Wrap;panel.Children.Add(nativeInfo);Route();
            Hint("FluentRDP  1.4.9   ·   界面跟随 Windows 深浅色设置");
        }
        W.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
            if(!W.IsVisible)return;var s=Forms.Screen.FromHandle(new WindowInteropHelper(W).Handle);
            var src=PresentationSource.FromVisual(W);if(src==null)return;
            var rect=new Rect(s.WorkingArea.X,s.WorkingArea.Y,s.WorkingArea.Width,s.WorkingArea.Height);rect.Transform(src.CompositionTarget.TransformFromDevice);
            W.MaxHeight=Math.Max(280,rect.Height-18);
            if(W.Top+W.ActualHeight>rect.Bottom-8)W.Top=Math.Max(rect.Top+6,rect.Bottom-W.ActualHeight-8);
        }));
    }
    internal static Button DisplayTile(Window source,int id,bool yes,string details,Action toggle){
        var b=Ui.Btn("",toggle);b.Style=(Style)source.Resources["FlyItem"];
        b.Tag="screen-"+id;b.Margin=new Thickness(0,1,0,3);b.ToolTip="系统编号 "+id+"  ·  "+(yes?"点击取消选择":"点击选择");
        var content=new StackPanel{Margin=new Thickness(0,6,0,4),IsHitTestVisible=false,Background=Brushes.Transparent};
        var frame=new Border{Width=135,Height=80,CornerRadius=new CornerRadius(7),Padding=new Thickness(2),BorderThickness=new Thickness(2),BorderBrush=yes?Ui.B("Accent"):Ui.B("Edge"),Background=Ui.B("Card")};
        var face=new Grid{ClipToBounds=true};
        var brush=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,.83)};
        var colors=yes?new[]{"#37B6FF","#087BFC","#1243DA"}:Ui.Dark?new[]{"#4B566A","#3D475C","#344053"}:new[]{"#EBF0F7","#D7E1EF","#BFCDE0"};
        for(int i=0;i<3;i++)brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(colors[i]),i*.5));
        var glass=new Border{CornerRadius=new CornerRadius(4),Background=brush,Child=face};frame.Child=glass;
        var number=Ui.Label((id+1).ToString(),27);number.FontFamily=new FontFamily("Segoe UI");number.FontWeight=FontWeights.SemiBold;number.HorizontalAlignment=HorizontalAlignment.Center;
        number.Foreground=yes?Brushes.White:Ui.B("Muted");face.Children.Add(number);
        if(yes){var mark=Ui.Glyph("\uE73E",16);mark.Foreground=Brushes.White;mark.FontWeight=FontWeights.Bold;mark.VerticalAlignment=VerticalAlignment.Top;mark.HorizontalAlignment=HorizontalAlignment.Right;mark.Margin=new Thickness(0,6,6,0);face.Children.Add(mark);}
        content.Children.Add(frame);var silver=new LinearGradientBrush(Color.FromRgb(148,168,202),Color.FromRgb(224,233,247),90);
        content.Children.Add(new Border{Width=17,Height=8,Background=silver});
        content.Children.Add(new Border{Width=44,Height=3,Background=silver,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,0,0,4)});
        var caption=Ui.Label(details,11,"Muted");caption.HorizontalAlignment=HorizontalAlignment.Center;content.Children.Add(caption);
        System.Windows.Automation.AutomationProperties.SetName(b,"显示器 "+(id+1)+(yes?"，已选":"，未选"));b.Content=content;return b;
    }
    void Screens(){
        var ss=Forms.Screen.AllScreens;
        var wrap=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,4,0,0)};
        for(int i=0;i<ss.Length;i++){
            int id=i;var s=ss[id];
            wrap.Children.Add(DisplayTile(W,id,chosen.Contains(id),(s.Primary?"主屏  ":"")+s.Bounds.Width+" × "+s.Bounds.Height,
                ()=>{if(!chosen.Remove(id))chosen.Add(id);Status("");Switch(1);}));
        }
        var group=new StackPanel();group.Children.Add(wrap);
        var row=new DockPanel{Margin=new Thickness(14,0,11,5)};
        var check=Ui.Btn("查看屏幕布局",delegate{
            MessageBox.Show(W,string.Join("\n",ss.Select((s,i)=>"显示器 "+(i+1)+(s.Primary?"（主屏）":"")+"   ·   "+s.Bounds.Width+" × "+s.Bounds.Height+"   ·   坐标 ("+s.Bounds.X+", "+s.Bounds.Y+")")),"本机屏幕布局");
        });
        check.Style=(Style)W.Resources["Plain"];check.FontSize=12;check.Foreground=Ui.B("Accent");DockPanel.SetDock(check,Dock.Right);row.Children.Add(check);
        var msg=chosen.Count==0?"请选择至少一台显示器":"已选择 "+chosen.Count+" 台   ·   "+string.Join("、",chosen.Select(i=>"屏 "+(i+1)))+(chosen.Count>1?"（首选为主屏）":"");
        var note=Ui.Label(msg,12,chosen.Count==0?"Danger":"Muted");note.TextWrapping=TextWrapping.Wrap;row.Children.Add(note);
        group.Children.Add(row);panel.Children.Add(new Border{Background=Ui.B("Card"),BorderBrush=Ui.B("Edge"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),Child=group,Margin=new Thickness(0,2,0,2)});
    }
    internal void PrepareQuality(Profile profile){perf.SelectedIndex=profile.Quality;Remember(profile);}
    public void Remember(Profile p){
        if(remember.IsChecked==true)try{Settings.Remember(p);}catch{Status("连接记录未能写入。",true);}
    }
    void Connect(){
        try{
            var p=Collect();Status("");
            if(!p.UseSystem&&!p.MultiScreen&&p.DynamicOptIn&&MessageBox.Show(W,"动态调整会改变远程桌面分辨率，可能使图标重新排列。要继续吗？","动态分辨率",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){resolution.Text="仅缩放画面（保持布局）";Expand(true);Switch(1);return;}
            if(p.UseSystem){
                if(MessageBox.Show(W,"本次将交给系统 MSTSC，显示系统连接栏，Windows 可能优先显示保存过的账号。\n\n需要 FluentRDP 工具栏时，请取消「体验」中的系统模式。\n\n继续使用系统 MSTSC 吗？","系统连接模式",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                Settings.Native(p);Remember(p);Status("已交给系统远程桌面打开。");return;
            }
            var session=new Session(this,p,false);session.Show();
        }catch(Exception e){Status(Ui.Err(e),true);}
    }
}
}

