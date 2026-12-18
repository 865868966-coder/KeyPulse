using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Markup;
using Microsoft.Win32;
using ShapePath=System.Windows.Shapes.Path;
namespace KeyPulse {
internal static class Paint {
    public static Color C(string hex) {return (Color)ColorConverter.ConvertFromString(hex);}
    public static SolidColorBrush B(string hex) {var b=new SolidColorBrush(C(hex)); b.Freeze(); return b;}
    public static bool Night(string pref) {
        if(pref!="System") return pref=="Dark";
        return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0;
    }
    public static readonly FontFamily Font=new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
    public static ShapePath Glyph(string d,Brush b,double width) {
        return new ShapePath{Data=Geometry.Parse(d),Stroke=b,StrokeThickness=width,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
    }
}
internal sealed class Trend:FrameworkElement {
    public long[] Data=new long[60];
    public Color Blue,Purple;
    protected override void OnRender(DrawingContext dc) {
        double width=ActualWidth-6, height=ActualHeight-7;
        double max=Math.Max(1,Data.Max());
        var graph=new StreamGeometry(); var fill=new StreamGeometry();
        using(var line=graph.Open()) using(var area=fill.Open()) {
            var start=new Point(3,3+height*(1-Data[0]/max));
            line.BeginFigure(start,false,false);
            area.BeginFigure(new Point(3,height+6),true,true);area.LineTo(start,true,false);
            Point p=start;
            for(int i=1;i<60;i++){
                Point q=new Point(3+width*i/59,3+height*(1-Data[i]/max));
                double mid=(p.X+q.X)/2;
                var a=new Point(mid,p.Y);var b=new Point(mid,q.Y);
                line.BezierTo(a,b,q,true,true); area.BezierTo(a,b,q,true,true); p=q;
            }
            area.LineTo(new Point(p.X,height+6),true,false);
        }
        var tint=Blue; tint.A=56;
        dc.DrawGeometry(new LinearGradientBrush(tint,Color.FromArgb(0,Blue.R,Blue.G,Blue.B),90),null,fill);
        var pen=new Pen(new LinearGradientBrush(Blue,Purple,0),1.85){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        dc.DrawGeometry(null,pen,graph);
        dc.DrawEllipse(new SolidColorBrush(Purple),null,new Point(width+3,3+height*(1-Data[59]/max)),2.75,2.75);
    }
}
internal sealed class Card : Window {
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);
    public void SendBehindWork() {
        if(IsVisible&&!Topmost)
            SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle,new IntPtr(1),0,0,0,0,0x13);
    }
    readonly Canvas surface=new Canvas{Width=240,Height=136};
    readonly Border panel=new Border{Width=240,Height=136,CornerRadius=new CornerRadius(18),Child=null};
    readonly Trend trend=new Trend{Width=216,Height=27};
    readonly Ellipse badge=new Ellipse{Width=7,Height=7,Fill=Paint.B("#FF453A"),Visibility=Visibility.Collapsed,IsHitTestVisible=false};
    public void Badge(bool on) {badge.Visibility=on?Visibility.Visible:Visibility.Collapsed;}
    readonly Ellipse lamp=new Ellipse{Width=7,Height=7};
    readonly Border split=new Border{Width=1,Height=34};
    readonly TextBlock title,mouse,keys,ml,kl,from,to;
    readonly ShapePath mg,kg;
    readonly Canvas actions=new Canvas {Width=56,Height=28};
    readonly Button update=new Button{Content="检查更新",Width=68,Height=24,FontSize=12,FontWeight=FontWeights.Medium,Cursor=Cursors.Hand,BorderThickness=new Thickness(0)};
    readonly ShapePath theme,hide;
    public Action Toggle,Menu,Position,RequestUpdate;
    public bool Night;
    public string Ink,Muted,Bg,Highlight;
    public Card() {
        Width=264;Height=160;Title="KeyPulse";WindowStyle=WindowStyle.None;
        AllowsTransparency=true;Background=Brushes.Transparent;ShowInTaskbar=false;ShowActivated=false;
        ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.Manual;
        FontFamily=Paint.Font;UseLayoutRounding=false;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
        var frame=new Grid();
        frame.Children.Add(panel); Content=frame; panel.Child=surface;
        panel.Effect=new DropShadowEffect{BlurRadius=11,ShadowDepth=2,Opacity=.22,Direction=270};
        Add(lamp,15,13); title=Label("今日活动",28,7,12,FontWeights.SemiBold);
        Add(actions,177,3);
        update.Template=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
          <Border CornerRadius='12' Background='{TemplateBinding Background}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
          <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' Value='#350A84FF'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.65'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        update.Click+=(s,e)=>{e.Handled=true;if(RequestUpdate!=null)RequestUpdate();};
        Add(update,105,5); Add(badge,165,5);
        theme=Tool(0,"切换明暗",()=>{if(Toggle!=null) Toggle();});
        hide=Tool(28,"隐藏到托盘，继续统计",Hide); hide.Data=Geometry.Parse("M3.5 9H14.5"); hide.StrokeThickness=1.8;
        mg=Paint.Glyph("M3 7a6 6 0 0 1 12 0v5a6 6 0 0 1 -12 0z M9 4v3",Brushes.Black,1.65);
        kg=Paint.Glyph("M3 3H18Q20 3 20 5V14Q20 16 18 16H3Q1 16 1 14V5Q1 3 3 3Z M5 7h.4 M8.5 7h.4 M12 7h.4 M15.5 7h.4 M5 10h.4 M8.5 10h.4 M12 10h.4 M15.5 10h.4 M7 13h7",Brushes.Black,1.45);
        mg.RenderTransform=kg.RenderTransform=new ScaleTransform(.83,.83);
        Add(mg,14,33);Add(kg,133,33);
        ml=Label("鼠标",34,32,12,FontWeights.Medium);kl=Label("键盘",156,32,12,FontWeights.Medium);
        Add(split,119,38);
        mouse=Label("0",13,46,26,FontWeights.SemiBold); keys=Label("0",132,46,26,FontWeights.SemiBold);
        foreach(var label in new[]{mouse,keys}) {
            Typography.SetNumeralAlignment(label,FontNumeralAlignment.Tabular);
            label.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");
            label.RenderTransform=new TranslateTransform();
        }
        Add(trend,12,81);trend.ToolTip="最近 60 分钟 · 每分钟键鼠操作合计";
        from=Label("60 分钟前",15,111,11,FontWeights.Normal);to=Label("现在",203,111,11,FontWeights.Normal);
        Deactivated+=(s,e)=>Dispatcher.BeginInvoke((Action)(()=>{if(!IsActive) SendBehindWork();}));
        panel.MouseLeftButtonDown+=(s,e)=>{
            if(e.LeftButton==MouseButtonState.Pressed) {
                try { DragMove(); } catch(InvalidOperationException) {}
                if(Position!=null) Position();
            }
        };
        panel.MouseRightButtonUp+=(s,e)=>{e.Handled=true;if(Menu!=null) Menu();};
        SetTheme(false); Status(false,false);
    }

    void Add(UIElement el,double x,double y) {Canvas.SetLeft(el,x);Canvas.SetTop(el,y);surface.Children.Add(el);}
    TextBlock Label(string text,double x,double y,double size,FontWeight weight) {
        var t=new TextBlock{Text=text,FontSize=size,FontWeight=weight};Add(t,x,y);return t;
    }
    ShapePath Tool(int x,string tip,Action run) {
        var icon=Paint.Glyph("M1 1",Brushes.Black,1.5);
        var host=new Canvas{Width=28,Height=28};
        Canvas.SetLeft(icon,5); Canvas.SetTop(icon,5);host.Children.Add(icon);
        var box=new Border{Background=Brushes.Transparent,Child=host,CornerRadius=new CornerRadius(14),Cursor=Cursors.Hand,ToolTip=tip};
        Canvas.SetLeft(box,x);actions.Children.Add(box);
        box.MouseEnter+=(s,e)=>box.Background=Paint.B(Highlight);box.MouseLeave+=(s,e)=>box.Background=Brushes.Transparent;
        box.MouseLeftButtonDown+=(s,e)=>e.Handled=true;
        box.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;run();};return icon;
    }
    public void SetTheme(bool dark) {
        Night=dark; Ink=dark?"#F5F5F7":"#1D1D1F";Muted=dark?"#98989D":"#6E6E73";Bg=dark?"#232326":"#FAFAFC";Highlight=dark?"#3B3B40":"#E7E7ED";
        panel.Background=Paint.B(dark?"#F91C1C1E":"#F9F5F5F7");
        split.Background=Paint.B(dark?"#39393D":"#DFDFE5");
        var a=Paint.B(dark?"#0A84FF":"#007AFF");var b=Paint.B(dark?"#BF5AF2":"#AF52DE");
        mg.Stroke=a;kg.Stroke=b;trend.Blue=a.Color;trend.Purple=b.Color;trend.InvalidateVisual();
        title.Foreground=keys.Foreground=mouse.Foreground=Paint.B(Ink);
        ml.Foreground=kl.Foreground=from.Foreground=to.Foreground=hide.Stroke=theme.Stroke=Paint.B(Muted);
        update.Background=Paint.B(dark?"#163759":"#DEECFD");
        update.Foreground=Paint.B(dark?"#8CC9FF":"#005DBB");
        theme.Data=Geometry.Parse(dark?
            "M5.3 9a3.7 3.7 0 1 0 7.4 0a3.7 3.7 0 1 0 -7.4 0 M9 1V2.5 M9 15.5V17 M1 9H2.5 M15.5 9H17 M3.3 3.3l1 1 M13.7 13.7l1 1 M3.3 14.7l1 -1 M13.7 4.3l1 -1":
            "M15.8 11.1A7.1 7.1 0 1 1 7 2.2A7.1 7.1 0 0 0 15.8 11.1Z");
    }
    public void Status(bool paused,bool failed) {
        title.Text=failed?"保存异常":paused?"已暂停":"今日活动";
        lamp.Fill=Paint.B(failed?"#FF453A":paused?"#FF9F0A":"#30C66A");
        trend.Opacity=paused?.48:1;
    }
    void Digit(TextBlock text,long n) {
        string v=Clock.N(n); if(v==text.Text) return;
        text.Text=v; text.FontSize=v.Length<=7?26:v.Length<=9?21:16;
        if(IsVisible&&SystemParameters.ClientAreaAnimation)
            text.RenderTransform.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(1.6,0,TimeSpan.FromMilliseconds(150)));
    }
    public void Update(Count c,long[] values) {
        Digit(mouse,c.Mouse); Digit(keys,c.Keys);
        trend.Data=values;trend.InvalidateVisual();
    }
    public ContextMenu Popup() {
        var pop=new ContextMenu{Background=Paint.B(Bg),Foreground=Paint.B(Ink),FontFamily=Paint.Font,FontSize=13,Padding=new Thickness(5),HasDropShadow=true,MinWidth=202};
        pop.Template=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ContextMenu'><Border Background='{TemplateBinding Background}' CornerRadius='13' Padding='6' BorderThickness='1' BorderBrush='#28888888'><StackPanel IsItemsHost='True'/></Border></ControlTemplate>");
        var style=new Style(typeof(MenuItem));
        style.Setters.Add(new Setter(MenuItem.TemplateProperty,XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='MenuItem'><Border x:Name='Box' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Padding='12,5' CornerRadius='7' Background='Transparent'><ContentPresenter ContentSource='Header'/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Box' Property='Background' Value='"+Highlight+@"'/></Trigger></ControlTemplate.Triggers></ControlTemplate>")));
        // Only menu items use this template. Separators retain their own style.
        pop.Resources.Add(typeof(MenuItem),style);
        return pop;
    }
}
}
