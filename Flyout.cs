using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Input;
using System.Windows.Threading;
using System.Linq;
namespace FluentDesk {
internal sealed class Flyout {
    readonly Window styles;
    internal readonly StackPanel Rows=new StackPanel();
    internal readonly Border Card;
    readonly Popup popup;
    internal Action Back;
    internal bool IsOpen { get{return popup.IsOpen;} }
    internal Flyout(Window source,double width){
        styles=source;
        var scroll=new ScrollViewer{Content=Rows,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=Math.Min(425,SystemParameters.WorkArea.Height*.65),Focusable=false};
        Card=new Border{Background=Ui.B("Card"),CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),BorderBrush=Ui.B("Edge"),Width=width,Padding=new Thickness(5),Child=scroll,Margin=new Thickness(13,8,13,17),UseLayoutRounding=true};
        TextElementFont(Card);
        var grid=new Grid{Background=Brushes.Transparent,UseLayoutRounding=true};
        var shadow=new Border{CornerRadius=new CornerRadius(12),Background=Ui.B("Card"),Margin=Card.Margin,IsHitTestVisible=false};
        shadow.Effect=new DropShadowEffect{Color=Color.FromRgb(16,33,67),ShadowDepth=4,Direction=270,BlurRadius=15,Opacity=.22};
        grid.Children.Add(shadow);grid.Children.Add(Card);
        popup=new Popup{AllowsTransparency=true,StaysOpen=false,PopupAnimation=PopupAnimation.Fade,Child=grid,Placement=PlacementMode.Bottom,VerticalOffset=-4};
        grid.PreviewKeyDown+=(o,e)=>{
            if(e.Key==Key.Escape||e.Key==Key.Left){if(Back!=null)Back();else Close();e.Handled=true;}
            if(e.Key==Key.Down||e.Key==Key.Up){
                var buttons=Rows.Children.OfType<Button>().Where(x=>x.IsEnabled).ToList();
                int index=buttons.FindIndex(b=>b.IsKeyboardFocusWithin);
                if(buttons.Count>0)buttons[(index+(e.Key==Key.Down?1:-1)+buttons.Count)%buttons.Count].Focus();
                e.Handled=true;
            }
        };
        KeyboardNavigation.SetTabNavigation(grid,KeyboardNavigationMode.Cycle);
    }
    static void TextElementFont(Border host){
        System.Windows.Documents.TextElement.SetFontFamily(host,new FontFamily("Microsoft YaHei UI"));
        System.Windows.Documents.TextElement.SetFontSize(host,14);
        System.Windows.Documents.TextElement.SetForeground(host,Ui.B("Ink"));
    }
    internal void Reset(Action back=null){
        Back=back;Rows.Children.Clear();((ScrollViewer)Card.Child).ScrollToTop();
        if(popup.IsOpen)FocusFirst();
    }
    void FocusFirst(){
        Rows.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
            if(!popup.IsOpen)return;
            var b=Rows.Children.OfType<Button>().FirstOrDefault(x=>x.IsEnabled);if(b!=null)b.Focus();
        }));
    }
    internal void Line(){
        Rows.Children.Add(new Border{Height=1,Margin=new Thickness(5,4,5,4),Background=Ui.B("Edge"),Opacity=.78});
    }
    internal Button Add(string glyph,string text,Action act,string info="",bool marked=false,bool next=false,bool enabled=true,bool keep=false){
        var b=Ui.Btn("",delegate{if(!keep)Close();act();});
        b.Tag=text;b.Style=(Style)styles.Resources["FlyItem"];b.IsEnabled=enabled;b.Margin=new Thickness(0,1,0,1);
        System.Windows.Automation.AutomationProperties.SetName(b,text);
        var grid=new DockPanel{LastChildFill=true,Background=Brushes.Transparent,IsHitTestVisible=false};
        var check=Ui.Glyph(marked?"\uE73E":"",13);check.Foreground=Ui.B("Accent");check.Width=19;grid.Children.Add(check);
        var icon=Ui.Glyph(glyph,16);icon.Width=27;grid.Children.Add(icon);
        if(next){var arrow=Ui.Glyph("\uE76C",12);arrow.Margin=new Thickness(9,0,4,0);DockPanel.SetDock(arrow,Dock.Right);grid.Children.Add(arrow);}
        if(info!=""){var value=Ui.Label(info,13,"Muted");value.Margin=new Thickness(9,0,5,0);DockPanel.SetDock(value,Dock.Right);grid.Children.Add(value);}
        var title=Ui.Label(text,14);title.TextTrimming=TextTrimming.CharacterEllipsis;grid.Children.Add(title);
        b.Content=grid;Rows.Children.Add(b);return b;
    }
    internal void Open(FrameworkElement anchor,Action closed,bool center){
        popup.PlacementTarget=anchor;
        popup.HorizontalOffset=center?(anchor.ActualWidth-Card.Width)/2-13:-13;
        popup.Closed+=delegate{closed();};
        popup.IsOpen=true;FocusFirst();
    }
    internal void Close(){popup.IsOpen=false;}
    internal void ReleasePreview(){popup.Child=null;}
}
}
