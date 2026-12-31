using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.ComponentModel;

namespace FluentDesk {
internal sealed class MonitorPlan {
    internal readonly Rectangle[] Screens;
    internal readonly Rectangle Bounds;
    internal readonly Rectangle Primary;
    internal readonly string Selection;
    internal readonly string Topology;
    internal MonitorPlan(Rectangle[] all,int primary,int[] selected,string topology) {
        Topology=topology;
        if(selected==null){
            Screens=all;
            Primary=all[primary];
        }else{
            if(selected.Length<2||selected.Any(i=>i<0||i>=all.Length)||selected.Distinct().Count()!=selected.Length)
                throw new InvalidOperationException("显示器选择无效，请重新选择。");
            Screens=selected.Select(i=>all[i]).ToArray();
            Primary=Screens[0];
            Selection=string.Join(",",selected);
        }
        if(Screens.Length<2||Screens.Length>16)throw new InvalidOperationException("多屏模式支持 2 到 16 块显示器。");
        Bounds=Screens.Aggregate(Rectangle.Union);
        if(Bounds.Width>8192||Bounds.Height>8192)
            throw new InvalidOperationException("所选屏幕总宽或总高超过此客户端的 8192 像素限制，请减少显示器数量。");
    }
    internal static MonitorPlan Current(Profile profile){
        var screens=Screen.AllScreens;
        int[] ids=profile.Display==2?Profile.Ids(profile.Monitors):null;
        if(ids!=null&&(!Profile.Contiguous(ids)||(profile.Topology!=""&&profile.Topology!=Profile.Layout())))
            throw new InvalidOperationException("屏幕布局有变化，请重新选择相邻的显示器。");
        if(!Profile.Multi(profile.Display,ids==null?0:ids.Length,screens.Length))return null;
        return new MonitorPlan(screens.Select(x=>x.Bounds).ToArray(),Array.FindIndex(screens,x=>x.Primary),ids,Profile.Layout());
    }
    internal int BarLeft(int width,double fraction){
        return Primary.Left+(int)Math.Round(Math.Max(0,Primary.Width-width)*Math.Max(0,Math.Min(1,fraction)));
    }
    [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
    [DllImport("gdi32.dll")]static extern int CombineRgn(IntPtr dest,IntPtr a,IntPtr b,int mode);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll",SetLastError=true)]static extern int SetWindowRgn(IntPtr window,IntPtr region,bool redraw);
    // Clip holes in L-shaped layouts so an unselected display stays usable.
    internal void Clip(IntPtr window,bool enable){
        if(!enable){SetWindowRgn(window,IntPtr.Zero,true);return;}
        var region=CreateRectRgn(0,0,0,0);
        if(region==IntPtr.Zero)throw new Win32Exception();
        try{
            foreach(var r in Screens){
                var part=CreateRectRgn(r.Left-Bounds.Left,r.Top-Bounds.Top,r.Right-Bounds.Left,r.Bottom-Bounds.Top);
                if(part==IntPtr.Zero)throw new Win32Exception();
                try{if(CombineRgn(region,region,part,2)==0)throw new Win32Exception();}
                finally{DeleteObject(part);}
            }
            if(SetWindowRgn(window,region,true)==0)throw new Win32Exception();
            region=IntPtr.Zero; // Windows now owns the region.
        }finally{if(region!=IntPtr.Zero)DeleteObject(region);}
    }
}
}
