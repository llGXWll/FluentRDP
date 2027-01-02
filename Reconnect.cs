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
    internal void Update(int attempt,int limit,int seconds){
        Counter.Text="第 "+attempt+" 次，共 "+limit+" 次";
        Detail.Text=seconds>0?"连接中断，"+seconds+" 秒后重试":"正在恢复远程会话…";
        Retry.IsEnabled=seconds>0;
    }
    internal void Dismiss(){dismissing=true;Close();}
}

public partial class Session {
    internal ReconnectWindow reconnect;
    readonly DispatcherTimer retryTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
    int retryNumber,waitSeconds,retryLimit=5;
    bool connectingAgain;
    void RegisterReconnect(){
        retryTimer.Tick+=delegate{TickRetry();};
        Surface.On(17,new IMsTscAxEvents_OnAutoReconnectingEventHandler(OnRetry));
        Surface.On(33,new Action(()=>Later(Reconnected)));
        try{int n=Surface.Client.AdvancedSettings9.MaxReconnectAttempts;if(n>0)retryLimit=n;}catch(COMException){}
    }
    // The control needs this out parameter synchronously. Never call Connect inside the COM event.
    internal void OnRetry(int reason,int count,out AutoReconnectContinueState state){
        if(ending){state=AutoReconnectContinueState.autoReconnectContinueStop;return;}
        state=AutoReconnectContinueState.autoReconnectContinueManual;
        Later(()=>ScheduleRetry(count));
    }
    void ScheduleRetry(int count){
        if(ending)return;
        retryTimer.Stop();
        connectingAgain=false;
        retryNumber=Math.Max(retryNumber+1,count);
        if(retryNumber>retryLimit){Fail("重连未成功，请检查网络后重新连接。");return;}
        if(reconnect==null){
            if(activeMenu!=null)activeMenu.Close();
            resize.Stop();metric.Text="正在重连";metric.ToolTip=null;
            reconnect=new ReconnectWindow(parent,P.Endpoint,RetryNow,CancelReconnect){Owner=this,ShowActivated=!testing&&IsActive,Opacity=testing?0:1};
            reconnect.ContentRendered+=delegate{PositionReconnect();};
        }
        waitSeconds=retryNumber==1?3:5;
        reconnect.Update(retryNumber,retryLimit,waitSeconds);
        if(!reconnect.IsVisible&&WindowState!=WindowState.Minimized)reconnect.Show();
        if(!testing)retryTimer.Start();
    }
    void PositionReconnect(){
        if(reconnect==null||!reconnect.IsVisible||!full||plan==null)return;
        var h=new WindowInteropHelper(reconnect).Handle;Box r;
        if(GetWindowRect(h,out r)){
            var p=plan.Primary;
            SetWindowPos(h,IntPtr.Zero,p.Left+Math.Max(0,(p.Width-r.Right+r.Left)/2),p.Top+Math.Max(0,(p.Height-r.Bottom+r.Top)/2),0,0,0x15);
        }
    }
    internal void TickRetry(){
        if(reconnect==null||ending||connectingAgain)return;
        if(--waitSeconds<=0)RetryNow();
        else reconnect.Update(retryNumber,retryLimit,waitSeconds);
    }
    void RetryNow(){
        if(ending||reconnect==null||connectingAgain)return;
        retryTimer.Stop();connectingAgain=true;
        reconnect.Update(retryNumber,retryLimit,0);
        if(testing)return;
        try{Surface.Client.Connect();}
        catch(COMException){ScheduleRetry(retryNumber+1);}
    }
    void CancelReconnect(){
        if(ending||reconnect==null)return;
        ending=true;parent.Status("已取消重连。");Close();
    }
    void ClearReconnect(){
        retryTimer.Stop();retryNumber=0;connectingAgain=false;
        var old=reconnect;reconnect=null;
        if(old!=null)old.Dismiss();
    }
    internal void Reconnected(){
        bool focus=reconnect!=null&&reconnect.IsActive;
        ClearReconnect();metric.Text="已连接";lastW=0;SyncSampling();QueueResize();
        if(focus&&!testing)Surface.Focus();
    }
}
}
