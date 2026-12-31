using System;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Threading;
using System.IO;
using System.Threading;
using System.Diagnostics;
using FluentDesk;
class TestLoop {
 [STAThread] public static int Main(string[] args){
   try{
    var app=new Application();app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
    var listen=new TcpListener(IPAddress.IPv6Loopback,0);listen.Start();
    var profile=new Profile();profile.ParseHost("::1",((IPEndPoint)listen.LocalEndpoint).Port);
    var main=new Launcher();main.W.ShowActivated=false;main.W.ShowInTaskbar=false;main.W.Opacity=0;main.W.Show();
    bool accepted=false,starting=false,done=false,blank=false;
    var session=new Session(main,profile,true);session.Opacity=0;session.ShowInTaskbar=false;session.ShowActivated=false;
    session.Closed+=delegate{done=true;};
    session.Show();
    if(session.TestFailure!=null)throw session.TestFailure;
    bool multi=args.Length==1&&args[0]=="--multi";
    if(multi){
        session.Surface.Security.UseMultimon=true;
        session.SetFull(true);session.Surface.Client.FullScreen=true;
        if(!session.Surface.Security.UseMultimon||session.WindowStyle!=WindowStyle.None)throw new InvalidOperationException("Multimon not enabled");
    }
    session.Surface.On(1,new Action(delegate{starting=true;}));
    var clock=Stopwatch.StartNew();
    var frame=new DispatcherFrame();
    var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
    timer.Tick+=delegate{
      if(!accepted&&listen.Pending()){
        using(var c=listen.AcceptTcpClient()){
          accepted=true;
          var container=session.Surface.Parent;
          var front=container.GetChildAtPoint(new System.Drawing.Point(container.Width/2,container.Height/2),System.Windows.Forms.GetChildAtPointSkip.Invisible);
          blank=front!=null&&front!=session.Surface&&front.BackColor==System.Drawing.Color.White&&front.Bounds==container.ClientRectangle&&front.Text==""&&session.Background==System.Windows.Media.Brushes.White;
        }
        listen.Stop();
      }
      if(done||clock.ElapsedMilliseconds>7500){frame.Continue=false;timer.Stop();}
    };
    timer.Start();
    session.Surface.Client.Connect();
    Dispatcher.PushFrame(frame);
    File.WriteAllText("loop-report.txt","Multi="+multi+"; White before authentication="+blank+"; OnConnecting="+starting+"; IPv6 loopback accepted="+accepted+"; OnDisconnected closed session="+done);
    if(!done)session.Close();main.W.Close();app.Shutdown();
    return done&&starting&&accepted&&blank?0:2;
   }catch(Exception e){File.WriteAllText("loop-report.txt",e.ToString());return 1;}
 }
}

