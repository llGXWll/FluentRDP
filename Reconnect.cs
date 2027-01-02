using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using RdpInterop;

namespace FluentDesk {
internal sealed class ReconnectWindow : Window {
    internal readonly Button Retry,CancelRetry;
    internal readonly TextBlock Detail,Counter;
    bool dismissing;
    internal ReconnectWindow(Launcher launcher,string host,Action retry,Action cancel){
        Resources.MergedDictionaries.Add(launcher.W.Resources);
        Title="FluentRDP · 重新连接";Icon=Ui.Icon();ShowInTaskbar=false;
        Width=414;SizeToContent=SizeToContent.Height;WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        UseLayoutRounding=true;FontFamily=new FontFamily("Microsoft YaHei UI");FontSize=14;
        SetResourceReference(BackgroundProperty,"Back");
        SourceInitialized+=delegate{Ui.Frame(this);};
        var body=new StackPanel();Content=body;
        var main=new StackPanel{Margin=new Thickness(25,24,25,21)};body.Children.Add(main);
        var row=new DockPanel();
        var icon=new Grid{Width=42,Height=42,Margin=new Thickness(0,0,16,0)};
        var track=new System.Windows.Shapes.Ellipse{StrokeThickness=3.5};
        track.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"Bar");icon.Children.Add(track);
        var arc=new System.Windows.Shapes.Path{Data=Geometry.Parse("M 21,2 A 19,19 0 0 1 40,21"),StrokeThickness=3.5,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,RenderTransformOrigin=new Point(.5,.5)};
        arc.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"Accent");
        var turn=new RotateTransform();arc.RenderTransform=turn;icon.Children.Add(arc);
        if(SystemParameters.ClientAreaAnimation)
            turn.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,360,TimeSpan.FromSeconds(1.1)){RepeatBehavior=RepeatBehavior.Forever});
        Closed+=delegate{turn.BeginAnimation(RotateTransform.AngleProperty,null);};
        var screen=Ui.Glyph("\uE7F4",17);screen.HorizontalAlignment=HorizontalAlignment.Center;
        screen.SetResourceReference(TextBlock.ForegroundProperty,"Accent");icon.Children.Add(screen);
        row.Children.Add(icon);
        var titles=new StackPanel();
        var heading=Ui.Label("正在重新连接",20);heading.FontWeight=FontWeights.SemiBold;titles.Children.Add(heading);
        var address=Ui.Label(host,13,"Muted");address.FontFamily=new FontFamily("Segoe UI");
        address.Margin=new Thickness(0,3,0,0);address.TextTrimming=TextTrimming.CharacterEllipsis;address.ToolTip=host;titles.Children.Add(address);
        row.Children.Add(titles);main.Children.Add(row);
        var info=new DockPanel{Margin=new Thickness(0,20,0,0)};
        Counter=Ui.Label("",13,"Muted");DockPanel.SetDock(Counter,Dock.Right);info.Children.Add(Counter);
        Detail=Ui.Label("",14);info.Children.Add(Detail);main.Children.Add(info);
        var buttons=new Grid();
        buttons.ColumnDefinitions.Add(new ColumnDefinition());buttons.ColumnDefinitions.Add(new ColumnDefinition());
        Retry=Ui.Btn("立即重试",retry);Retry.Margin=new Thickness(0,0,5,0);Retry.IsDefault=true;
        Retry.SetResourceReference(Control.BackgroundProperty,"Accent");Retry.SetResourceReference(Control.ForegroundProperty,"OnAccent");Retry.BorderBrush=Brushes.Transparent;
        CancelRetry=Ui.Btn("取消重连",cancel);CancelRetry.Margin=new Thickness(5,0,0,0);Grid.SetColumn(CancelRetry,1);
        buttons.Children.Add(Retry);buttons.Children.Add(CancelRetry);
        var footer=new Border{Padding=new Thickness(24,16,24,16),BorderThickness=new Thickness(0,1,0,0),Child=buttons};
        footer.SetResourceReference(Border.BackgroundProperty,"Bar");footer.SetResourceReference(Border.BorderBrushProperty,"Edge");body.Children.Add(footer);
        PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape){e.Handled=true;cancel();}};
        Closing+=(o,e)=>{if(!dismissing){e.Cancel=true;Dispatcher.BeginInvoke(cancel);}};
    }
    internal void Update(int attempt,int limit,int seconds,bool offline,bool native){
        Counter.Text=attempt>0?"第 "+attempt+" 次，共 "+limit+" 次":"";
        Detail.Text=offline?"正在等待网络恢复…":seconds>0?"连接中断，"+seconds+" 秒后重试":"正在恢复远程会话…";
        Retry.Visibility=native?Visibility.Collapsed:Visibility.Visible;
        Retry.IsEnabled=!native&&!offline&&seconds>0;
    }
    internal void Dismiss(){dismissing=true;Close();}
}

public partial class Session {
    internal ReconnectWindow reconnect;
    readonly DispatcherTimer retryTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
    enum Recovery { Idle, Offline, Native, Backoff, Connecting }
    Recovery recovery;
    bool offline;
    int waitSeconds,attempts,limit=20,fallbackCount;
    const int FallbackLimit=5;
    void RegisterReconnect(){
        // Leave network-change detection and the native ARC cookie enabled.
        var adv=Surface.Client.AdvancedSettings9;
        try{adv.MaxReconnectAttempts=limit;}catch(COMException){}
        try{int n=adv.MaxReconnectAttempts;if(n>0)limit=n;}catch(COMException){}
        dialogGuard=new DialogGuard(new WindowInteropHelper(this).Handle);
        WatchReconnectDialog();RefreshDialogThreads();
        retryTimer.Tick+=delegate{TickRetry();};
        Surface.On(17,new IMsTscAxEvents_OnAutoReconnectingEventHandler(OnRetry));
        Surface.On(34,new IMsTscAxEvents_OnAutoReconnecting2EventHandler(OnNetworkRetry));
        Surface.On(33,new Action(()=>Later(Reconnected)));
        if(!testing)System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged+=NetworkChanged;
    }
    void NetworkChanged(object sender,System.Net.NetworkInformation.NetworkAvailabilityEventArgs e){
        if(!Dispatcher.HasShutdownStarted)Later(()=>NetworkState(e.IsAvailable));
    }
    internal void NetworkState(bool available){
        if(ending||(!logged&&recovery==Recovery.Idle))return;
        offline=!available;
        if(offline&&recovery==Recovery.Idle)recovery=Recovery.Offline;
        if(available&&recovery==Recovery.Offline){
            // A short outage may have left the original transport intact.
            ClearReconnect();metric.Text="已连接";RestoreRemoteFocus();return;
        }
        if(recovery==Recovery.Idle)return;
        if(available&&recovery==Recovery.Backoff)waitSeconds=1;
        RenderRecovery();
    }
    internal void OnRetry(int reason,int count,out AutoReconnectContinueState state){
        state=ending?AutoReconnectContinueState.autoReconnectContinueStop:
            AutoReconnectContinueState.autoReconnectContinueAutomatic;
        if(!ending)Later(()=>NativeProgress(reason,count,0,null));
    }
    internal void OnNetworkRetry(int reason,bool available,int count,int maximum){
        Later(()=>NativeProgress(reason,count,maximum,available));
    }
    void NativeProgress(int reason,int count,int maximum,bool? available){
        if(ending)return;
        recovery=Recovery.Native;retryTimer.Stop();
        if(available.HasValue)offline=!available.Value;
        if(maximum>0)limit=maximum;
        attempts=Math.Max(1,count);
        RenderRecovery();RecordRecovery(reason,0);
    }
    void RenderRecovery(){
        if(ending||recovery==Recovery.Idle)return;
        if(reconnect==null){
            if(activeMenu!=null)activeMenu.Close();
            resize.Stop();metric.ToolTip=null;
            reconnect=new ReconnectWindow(parent,P.Endpoint,RetryNow,CancelReconnect){Owner=this,ShowActivated=!testing&&IsActive,Opacity=testing?0:1};
            reconnect.ContentRendered+=delegate{PositionReconnect();};
            RefreshDialogThreads();HideDuplicateReconnect();
        }
        metric.Text=offline?"等待网络":"正在重连";
        bool native=recovery==Recovery.Native||recovery==Recovery.Offline;
        int count=recovery==Recovery.Offline?0:native?attempts:fallbackCount+(recovery==Recovery.Backoff?1:0);
        reconnect.Update(count,native?limit:FallbackLimit,recovery==Recovery.Backoff?waitSeconds:0,offline,native);
        if(!reconnect.IsVisible&&WindowState!=WindowState.Minimized)reconnect.Show();
    }
    internal static bool Recoverable(int reason,int extended){
        // Never retry explicit logoff, policy, licensing or authentication failures.
        if(extended!=0)return false;
        switch(reason){
            case 260:case 264:case 516:case 520:case 772:case 1028:
            case 1288:case 1540:case 1796:case 2308:return true;
            default:return false;
        }
    }
    internal bool AfterDisconnect(int reason,int extended){
        RecordRecovery(reason,extended);
        if(!logged||!Recoverable(reason,extended)||fallbackCount>=FallbackLimit)return false;
        if(recovery==Recovery.Backoff)return true;
        if(!testing)offline=!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable();
        recovery=Recovery.Backoff;waitSeconds=fallbackCount==0?3:5;
        RenderRecovery();
        if(!testing)retryTimer.Start();
        return true;
    }
    internal void TickRetry(){
        if(ending||recovery!=Recovery.Backoff||offline)return;
        if(--waitSeconds<=0)RetryNow();else RenderRecovery();
    }
    void RetryNow(){
        // Only a terminal OnDisconnected can enter Backoff. Never call Connect
        // while Windows is reconnecting or while a previous call is pending.
        if(ending||offline||recovery!=Recovery.Backoff)return;
        retryTimer.Stop();
        recovery=Recovery.Connecting;fallbackCount++;
        RenderRecovery();
        if(testing)return;
        try{
            if(Surface.Client.Connected!=0){
                Fail("远程连接状态已变化，请重新连接。");return;
            }
            Surface.Client.Connect();
        }catch(COMException ex){
            Fail("无法重新建立连接。"+Ui.Err(ex));
        }
    }
    void CancelReconnect(){
        if(ending||reconnect==null)return;
        ending=true;parent.Status("已取消重连。");Close();
    }
    void ClearReconnect(){
        retryTimer.Stop();recovery=Recovery.Idle;offline=false;
        attempts=waitSeconds=fallbackCount=0;
        var old=reconnect;reconnect=null;
        if(old!=null)old.Dismiss();
    }
    internal void Reconnected(){
        if(ending)return;
        ClearReconnect();RefreshDialogThreads();metric.Text="已连接";lastW=0;SyncSampling();QueueResize();
        RestoreRemoteFocus();
    }
    void RecordRecovery(int code,int extended){
        if(dialogGuard!=null)dialogGuard.RecordRetry(full,recovery.ToString(),code,extended,offline);
    }
    void PositionReconnect(){
        if(reconnect==null||!reconnect.IsVisible||!full||plan==null)return;
        var h=new WindowInteropHelper(reconnect).Handle;Box r;
        if(GetWindowRect(h,out r)){
            var p=plan.Primary;
            SetWindowPos(h,IntPtr.Zero,p.Left+Math.Max(0,(p.Width-r.Right+r.Left)/2),p.Top+Math.Max(0,(p.Height-r.Bottom+r.Top)/2),0,0,0x15);
        }
    }
}
}
