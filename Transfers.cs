using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace FluentDesk {
public partial class Session {
    internal Button FileButton;
    TextBlock fileChevron;
    Button menuOwner;
    void AddFileButton(StackPanel right){
        FileButton=Ui.Btn("",()=>OpenToolbarMenu(FileButton,fileChevron,m=>BuildFileMenu(m,logged&&reconnect==null,P.Clipboard)));
        FileButton.Style=(Style)parent.W.Resources["Plain"];
        FileButton.ToolTip="文件传输";
        System.Windows.Automation.AutomationProperties.SetName(FileButton,"文件传输");
        var cap=Ui.H();cap.Children.Add(Ui.Glyph("\uE8B7",15));
        var label=Ui.Label("  文件  ",13);cap.Children.Add(label);
        fileChevron=Ui.Glyph("\uE70D",10);cap.Children.Add(fileChevron);
        FileButton.Content=cap;right.Children.Add(FileButton);
        var panel=(DockPanel)right.Parent;
        panel.SizeChanged+=delegate{AdjustBar(right,label);};
    }
    void AdjustBar(StackPanel right,TextBlock label){
        double w=((DockPanel)right.Parent).ActualWidth;
        label.Visibility=w<600?Visibility.Collapsed:Visibility.Visible;
        metric.Visibility=w<560?Visibility.Collapsed:Visibility.Visible;
    }
    void OpenToolbarMenu(Button anchor,TextBlock arrow,Action<Flyout> build){
        if(activeMenu!=null&&activeMenu.IsOpen){
            bool same=menuOwner==anchor;activeMenu.Close();if(same)return;
        }
        var menu=new Flyout(parent.W,325);activeMenu=menu;menuOwner=anchor;menuOpen=true;
        anchor.Background=Ui.B("Hover");arrow.Text="\uE70E";
        build(menu);
        menu.Open(anchor,delegate{
            if(menuOwner!=anchor||activeMenu==menu){anchor.Background=Brushes.Transparent;arrow.Text="\uE70D";}
            if(activeMenu==menu){menuOpen=false;lastOver=DateTime.Now;activeMenu=null;menuOwner=null;RestoreRemoteFocus();}
        },true);
    }
    static void FileHint(Flyout m,string text,bool heading){
        var note=Ui.Label(text,12,heading?"Accent":"Muted");
        note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(13,6,12,6);
        if(heading)note.FontWeight=FontWeights.SemiBold;
        m.Rows.Children.Add(note);
    }
    internal void BuildFileMenu(Flyout m,bool connected,bool share){
        m.Reset();
        bool allow=connected&&share;
        FileHint(m,"本机 → 远端",true);
        m.Add("\uE898","发送文件",()=>PickFiles(false),"可多选",false,false,allow);
        m.Add("\uE8B7","发送文件夹",()=>PickFiles(true),"含子目录",false,false,allow);
        if(allow)FileHint(m,"选择后，在远端目标文件夹按 Ctrl+V。",false);
        m.Line();FileHint(m,"远端 → 本机",true);
        m.Add("\uE896","打开本机接收目录",OpenInbox,"文档",false,false,allow);
        if(allow)FileHint(m,"先在远端选中文件按 Ctrl+C，打开本机接收目录后按 Ctrl+V。",false);
        m.Line();
        FileHint(m,!share?"请在「本地资源」中启用共享剪贴板并重新连接。":!connected?"登录远程桌面后即可使用。":"使用共享剪贴板。复制完成前请保持连接，不要复制其他内容。",false);
    }
    internal static StringCollection TransferList(string[] paths){
        var list=new StringCollection();
        foreach(string path in paths){
            if(!File.Exists(path)&&!Directory.Exists(path))throw new IOException("文件或文件夹已不存在。");
            var full=Path.GetFullPath(path);
            if(full.TrimEnd('\\').Equals(Path.GetPathRoot(full).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选择具体文件夹，不能发送整个磁盘。");
            list.Add(full);
        }
        if(list.Count==0)throw new IOException("请选择文件。");
        return list;
    }
    bool CanTransfer(){return !ending&&logged&&reconnect==null&&P.Clipboard;}
    void PickFiles(bool folder){
        if(!CanTransfer())return;
        try{
            string[] paths;
            if(folder){
                using(var picker=new System.Windows.Forms.FolderBrowserDialog{Description="选择要复制到远端的本机文件夹",ShowNewFolderButton=false}){
                    if(picker.ShowDialog(Surface)!=System.Windows.Forms.DialogResult.OK)return;
                    paths=new[]{picker.SelectedPath};
                }
            }else{
                var picker=new Microsoft.Win32.OpenFileDialog{Title="发送本机文件到远端",Multiselect=true,CheckFileExists=true,DereferenceLinks=false};
                if(picker.ShowDialog(this)!=true)return;
                paths=picker.FileNames;
            }
            if(!CanTransfer())return;
            var list=TransferList(paths);
            Activate();Surface.Focus();
            Clipboard.SetFileDropList(list);
            var tip=new ToolTip{Content="已复制 "+list.Count+" 项，请到远端文件夹按 Ctrl+V",PlacementTarget=FileButton,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,Background=Ui.B("Card"),Foreground=Ui.B("Ink"),BorderBrush=Ui.B("Edge"),Padding=new Thickness(12,7,12,7)};
            tip.IsOpen=true;
            var hide=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
            hide.Tick+=delegate{hide.Stop();tip.IsOpen=false;};hide.Start();
        }catch(Exception ex){if(!ending)MessageBox.Show(this,"无法复制到剪贴板。"+Ui.Err(ex),"文件传输");}
    }
    void OpenInbox(){
        if(!CanTransfer())return;
        try{
            var docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if(string.IsNullOrEmpty(docs))throw new IOException("找不到本机文档目录。");
            var folder=Directory.CreateDirectory(Path.Combine(docs,"FluentRDP 接收"));
            Process.Start(new ProcessStartInfo(folder.FullName){UseShellExecute=true});
        }catch(Exception ex){if(!ending)MessageBox.Show(this,"无法打开接收目录。"+Ui.Err(ex),"文件传输");}
    }
}
}
