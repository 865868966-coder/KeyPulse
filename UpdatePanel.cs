using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace KeyPulse {
internal sealed partial class Host {
    DispatcherTimer updateTimer;
    Window updateWindow;
    TextBlock heading,detail;
    ScrollViewer scroll;
    Button primary;
    Action next;
    bool checking,downloading;
    public string PendingUpdate {get;private set;}
    static readonly string Exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
    void StartUpdates() {
        try {if(!Updates.Newer(prefs.AvailableTag,Updates.Current)) prefs.AvailableTag=null;}
        catch(InvalidDataException){prefs.AvailableTag=null;}
        card.Badge(prefs.AvailableTag!=null);
        updateTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(10)};
        updateTimer.Tick+=(s,e)=>{
            updateTimer.Interval=TimeSpan.FromMinutes(5);
            if(!locked&&!sleeping&&Updates.Due(prefs.AutoCheck,prefs.LastCheckUtc,DateTime.UtcNow)) CheckUpdate(false);
        };
        updateTimer.Start();
    }
    void OpenUpdates() {
        if(menu!=null && menu.IsOpen) menu.IsOpen=false;
        if(updateWindow!=null) {
            if(updateWindow.WindowState==WindowState.Minimized) updateWindow.WindowState=WindowState.Normal;
            updateWindow.Activate();return;
        }
        CheckUpdate(true);
    }
    void UpdateMenu() {
        Item(prefs.AvailableTag==null?"检查更新  ·  "+Updates.Current:"检查更新  ·  "+prefs.AvailableTag+" 可用",OpenUpdates);
        if(prefs.AvailableTag!=null) {
            var item=(MenuItem)menu.Items[menu.Items.Count-1];
            var label=new StackPanel{Orientation=Orientation.Horizontal};
            label.Children.Add(new System.Windows.Shapes.Ellipse{Width=7,Height=7,Fill=Paint.B("#FF453A"),Margin=new Thickness(0,0,9,0)});
            label.Children.Add(new TextBlock{Text=(string)item.Header});
            item.Header=label;
        }
        Item(Mark(prefs.AutoCheck,"每天自动检查更新"),()=>{prefs.AutoCheck=!prefs.AutoCheck; SavePrefs();});
    }
    Button MakeButton(string text,bool accent,Action action) {
        var b=new Button{Content=text,Padding=new Thickness(15,8,15,8),FontSize=13,BorderThickness=new Thickness(0),
            Background=Paint.B(accent?"#006EE6":card.Highlight),Foreground=accent?Brushes.White:Paint.B(card.Ink),
            Cursor=System.Windows.Input.Cursors.Hand};
        b.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
            <Border Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}' CornerRadius='9'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
            <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='Opacity' Value='0.8'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        b.Click+=(s,e)=>action();return b;
    }
    void Panel() {
        if(updateWindow!=null) {updateWindow.Activate();return;}
        var w=new Window{Width=464,SizeToContent=SizeToContent.Height,MaxWidth=SystemParameters.WorkArea.Width,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.NoResize,Title="KeyPulse · 软件更新",
            Background=Paint.B(card.Bg),Foreground=Paint.B(card.Ink),FontFamily=Paint.Font};
        var content=new StackPanel{Margin=new Thickness(24,21,24,22)};
        content.Children.Add(new TextBlock{Text="KeyPulse    /    当前版本 "+Updates.Current,FontSize=13,Foreground=Paint.B(card.Muted)});
        heading=new TextBlock{FontSize=23,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,7,0,12),TextWrapping=TextWrapping.Wrap};
        detail=new TextBlock{FontSize=14,LineHeight=23,TextWrapping=TextWrapping.Wrap,Foreground=Paint.B(card.Ink)};
        content.Children.Add(heading);
        content.Children.Add(scroll=new ScrollViewer{Content=detail,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=Math.Max(110,Math.Min(280,SystemParameters.WorkArea.Height-260))});
        var bar=new DockPanel{Margin=new Thickness(0,20,0,0),LastChildFill=false};
        var online=MakeButton("GitHub 版本页",false,()=>Open(Updates.Site));
        DockPanel.SetDock(online,Dock.Left);bar.Children.Add(online);
        primary=MakeButton("检查中…",true,()=>{if(next!=null)next();});
        DockPanel.SetDock(primary,Dock.Right);bar.Children.Add(primary);content.Children.Add(bar);
        w.Content=content;updateWindow=w;
        w.Closed+=(s,e)=>{updateWindow=null;next=null;};
#if TEST
        w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-30000;w.Top=-30000;w.ShowActivated=false;w.ShowInTaskbar=false;
#endif
        w.Show();
    }
    void Describe(string title,string body,string action,Action run) {
        if(updateWindow==null)return;
        heading.Text=title;detail.Text=body;primary.Content=action;next=run;primary.IsEnabled=run!=null;
        scroll.ScrollToTop();
    }
    async void CheckUpdate(bool manual) {
        if(downloading) {
            if(updateWindow!=null) updateWindow.Activate();
            else if(manual) MessageBox.Show("正在结束上次下载，请稍后重试。","KeyPulse");
            return;
        }
        if(manual) {
            Panel();
            Describe("正在检查更新…","正从 GitHub 读取最新正式版信息。不会发送键鼠统计。","检查中…",null);
        }
        if(checking)return;
        checking=true;
        try {
            prefs.LastCheckUtc=DateTime.UtcNow.Ticks;SavePrefs();
#if TEST
            var r=await Task.Run(()=>Probe());
#else
            var r=await Task.Run(()=>Updates.Check());
#endif
            if(quitting)return;
            prefs.AvailableTag=r==null?null:r.tag_name;
            SavePrefs();card.Badge(r!=null);
            if(r==null) Describe("已是最新版本","当前无需更新。统计和周报仍在本机运行。","完成",()=>updateWindow.Close());
            else {
                string notes=(r.body??"").Replace("**","").Replace("### ","").Replace("\u0060","").Trim();
                if(notes.Length>5000)notes=notes.Substring(0,5000)+"…";
                Describe("发现新版本 "+r.tag_name,"更新会保存统计并重启程序。历史数据和偏好设置将保留。\n\n"+notes,"更新并重启",()=>Install(r));
            }
        }catch(Exception ex){Describe("检查未完成",Updates.Error(ex)+"\n统计不会中断。","重试",()=>CheckUpdate(true));}
        finally{checking=false;}
    }
    async void Install(Release release) {
        if(downloading||quitting) return;
        downloading=true;
        Describe("正在下载 "+release.tag_name,"正在验证下载包与程序版本。关闭此窗口会取消安装。","请稍候…",null);
        string path=null;
        try {
            path=await Task.Run(()=>Updates.Stage(release,Exe));
            if(quitting||updateWindow==null)return;
            if(locked||sleeping) {Describe("更新已取消","电脑已锁定或进入睡眠。解锁后可重试。","重新检查",()=>CheckUpdate(true));return;}
            Flush();
            PendingUpdate=path;path=null;
            quitting=true;app.Shutdown();
        }catch(Exception ex){Describe("未能安装更新",Updates.Error(ex),"重试",()=>CheckUpdate(true));}
        finally{Updates.Discard(path);downloading=false;}
    }
#if TEST
    internal Func<Release> Probe=()=>null;
    internal Window UpdateDialog {get{return updateWindow;}}
    internal string Result {get{return heading.Text;}}
    internal ContextMenu Options {get{BuildMenu();return menu;}}
    internal bool MenuOpen {get{return menu!=null&&menu.IsOpen;}}
#endif
}
}
