using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using RdpInterop;
namespace FluentDesk {
    [ComImport,Guid("C1E6743A-41C1-4A74-832A-0DD06C1C7A0E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPasswordSink {void SetClearTextPassword(IntPtr value);}
    internal sealed class Login:Window {
        readonly PasswordBox password;
        internal readonly TextBlock account,target;
        internal readonly Button submit;
        internal Login(Launcher launch,Profile p){
            Resources.MergedDictionaries.Add(launch.W.Resources);
            Width=450;SizeToContent=SizeToContent.Height;ResizeMode=ResizeMode.NoResize;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Title="FluentRDP  ·  远程桌面登录";Icon=Ui.Icon();ShowInTaskbar=false;
            Background=Ui.B("Back");Foreground=Ui.B("Ink");FontFamily=new FontFamily("Microsoft YaHei UI");FontSize=14;
            UseLayoutRounding=true;
            SourceInitialized+=delegate{Ui.Frame(this);};
            var stack=new StackPanel();Content=stack;
            var intro=new DockPanel{Margin=new Thickness(26,22,26,18)};
            intro.Children.Add(new Image{Source=Ui.Icon(),Width=51,Height=51,Margin=new Thickness(0,0,16,0)});
            var titles=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var title=Ui.Label("登录远程电脑",21);title.FontWeight=FontWeights.SemiBold;titles.Children.Add(title);
            target=Ui.Label(p.Endpoint,13,"Muted");target.FontFamily=new FontFamily("Segoe UI");target.TextWrapping=TextWrapping.Wrap;target.Margin=new Thickness(0,3,0,0);titles.Children.Add(target);
            intro.Children.Add(titles);stack.Children.Add(intro);
            var form=new StackPanel{Margin=new Thickness(26,0,26,20)};stack.Children.Add(form);
            var user=new DockPanel{Margin=new Thickness(0,0,0,16)};
            var person=Ui.Glyph("\uE77B",16);person.Margin=new Thickness(1,0,9,0);user.Children.Add(person);
            var edit=Ui.Btn("更改账号",()=>{DialogResult=false;});edit.Style=(Style)launch.W.Resources["Plain"];
            edit.Foreground=Ui.B("Accent");edit.FontSize=13;DockPanel.SetDock(edit,Dock.Right);user.Children.Add(edit);
            account=Ui.Label(p.User,15);account.FontWeight=FontWeights.SemiBold;account.TextWrapping=TextWrapping.Wrap;user.Children.Add(account);form.Children.Add(user);
            var tip=Ui.Label("密码");tip.FontWeight=FontWeights.SemiBold;form.Children.Add(tip);
            var box=new Border{CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1,1,1,2),Background=Ui.B("Card"),BorderBrush=Ui.B("Edge"),Height=41,Margin=new Thickness(0,7,0,9)};
            var field=new DockPanel();var key=Ui.Glyph("\uE72E",16);key.Margin=new Thickness(12,0,9,0);field.Children.Add(key);
            password=new PasswordBox{MaxLength=256,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Foreground=Ui.B("Ink"),CaretBrush=Ui.B("Ink"),FontSize=17,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)};
            field.Children.Add(password);box.Child=field;form.Children.Add(box);
            box.PreviewMouseLeftButtonDown+=delegate{password.Focus();};
            password.GotKeyboardFocus+=delegate{box.BorderBrush=Ui.B("Accent");};password.LostKeyboardFocus+=delegate{box.BorderBrush=Ui.B("Edge");};
            form.Children.Add(Ui.Label("仅用于本次连接，FluentRDP 不保存密码。",12,"Muted"));
            var footer=Ui.H();footer.HorizontalAlignment=HorizontalAlignment.Right;
            submit=Ui.Btn("连接",()=>{DialogResult=true;});submit.IsDefault=true;submit.Width=100;submit.Background=Ui.B("Accent");submit.Foreground=Ui.B("OnAccent");submit.BorderBrush=Brushes.Transparent;submit.IsEnabled=false;
            password.PasswordChanged+=delegate{using(var s=password.SecurePassword)submit.IsEnabled=s.Length>0;};
            footer.Children.Add(submit);var cancel=Ui.Btn("取消",()=>{DialogResult=false;});cancel.IsCancel=true;cancel.Width=90;cancel.Margin=new Thickness(9,0,0,0);footer.Children.Add(cancel);
            stack.Children.Add(new Border{Background=Ui.B("Bar"),BorderBrush=Ui.B("Edge"),BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(22,14,25,14),Child=footer});
            Loaded+=delegate{password.Focus();};
        }
        internal static void ApplyName(IMsRdpClient9 c,string text){
            int i=text.IndexOf('\\');c.Domain=i>0?text.Substring(0,i):"";c.UserName=i>0?text.Substring(i+1):text;
        }
        internal static bool Ask(Launcher launch,Window owner,Profile p,RdpSurface surface){
            if(p.User.Length==0)return true;
            var dialog=new Login(launch,p){Owner=owner};
            try{
                if(dialog.ShowDialog()!=true)return false;
                using(var secret=dialog.password.SecurePassword){
                    if(secret.Length==0)return false;
                    ApplyName(surface.Client,p.User);
                    IntPtr bstr=Marshal.SecureStringToBSTR(secret);
                    try{((IPasswordSink)surface.Client).SetClearTextPassword(bstr);}
                    finally{Marshal.ZeroFreeBSTR(bstr);}
                }
                return true;
            }finally{dialog.password.Clear();}
        }
    }
}
