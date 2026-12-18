using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Microsoft.Win32;
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly:System.Reflection.AssemblyTitle("KeyPulse")]
[assembly:System.Reflection.AssemblyDescription("KeyPulse 桌面键鼠统计")]
[assembly:System.Reflection.AssemblyVersion("1.2.2.0")]
namespace KeyPulse {
internal sealed partial class Host:IDisposable {
    readonly Application app;
    readonly string folder,config,reportsPath;
    readonly Settings prefs;
    readonly Store db;
    readonly Meter meter;
    readonly Reports reports;
    readonly Input input;
    readonly Card card;
    readonly Forms.NotifyIcon tray;
    readonly Forms.ContextMenu trayMenu;
    readonly System.Drawing.Icon logo;
    readonly DispatcherTimer tick;
    readonly bool test;
    Window toast;
    ContextMenu menu;
    bool locked,sleeping,quitting,needsPaint=true,needsSave;
    long minute=-1, lastFlushMinute=-1;
    string error;
    DateTime nextSave=DateTime.MinValue, nextRetry;
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    public Host(Application application,string dir,bool testing) {
        test=testing; app=application; folder=dir;
        Directory.CreateDirectory(folder);
        config=Path.Combine(folder,"Settings.xml"); reportsPath=Path.Combine(folder,"Reports");
        bool first=!File.Exists(config);
        prefs=Settings.Read(config);
        if(first && DateTime.Now>=Clock.Monday(DateTime.Now).AddDays(4).AddHours(17)) {
            var monday=Clock.Monday(DateTime.Today);
            if(DateTime.Today>=monday.AddDays(5)) prefs.Next=monday.AddDays(7);
            else prefs.Announced=monday; // First launch after the cut-off: only create the final report.
        }
        db=new Store(Path.Combine(folder,"Activity.sqlite"));
        meter=new Meter(db,DateTime.Now,false);
        reports=new Reports(db,reportsPath);
        card=new Card{Topmost=prefs.Top};
        card.Toggle=()=>Theme(card.Night?"Light":"Dark");
        card.Menu=ShowMenu;card.Position=Remember;card.RequestUpdate=OpenUpdates;
        card.Closing+=(s,e)=>{if(!quitting){e.Cancel=true;card.Hide();}};
        Theme(prefs.Theme); Place(false);
        input=new Input((m,k)=>{if(!test) {meter.Hit(DateTime.Now,m,k);needsPaint=true;}});
        logo=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
        // NotifyIcon handles right-click natively, even while the WPF card is hidden.
        trayMenu=new Forms.ContextMenu(new[]{new Forms.MenuItem("退出 KeyPulse",(s,e)=>RequestExit())});
        tray=new Forms.NotifyIcon {Text="KeyPulse",Icon=logo,ContextMenu=trayMenu};
        tray.MouseClick+=TrayClick;
        if(!test) {
            tray.Visible=true;
            try { Startup(prefs.Start); } catch(Exception ex) {prefs.Start=false;Warn("无法设置登录启动",ex);}
            SystemEvents.UserPreferenceChanged+=Preference;
            SystemEvents.PowerModeChanged+=Power;
            SystemEvents.SessionSwitch+=Session;
            SystemEvents.DisplaySettingsChanged+=Displays;
            app.SessionEnding+=(s,e)=>{quitting=true;Flush();};
        }
        Listen(); SavePrefs(); Refresh(); RunClock();
        tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
        tick.Tick+=(s,e)=>RunClock();tick.Start();
        if(!test) {card.Show();card.SendBehindWork();StartUpdates();}
    }
    void Warn(string title,Exception e) {MessageBox.Show(title+"\n"+e.Message,"KeyPulse",MessageBoxButton.OK,MessageBoxImage.Warning);}
    void OnUi(Action action) {
        if(!quitting) app.Dispatcher.BeginInvoke((Action)(()=>{if(!quitting) action();}));
    }
    public void Reveal() { OnUi(ShowCard); }
    void Preference(object s,UserPreferenceChangedEventArgs e) { OnUi(()=>{ if(prefs.Theme=="System") Theme("System"); }); }
    void Power(object s,PowerModeChangedEventArgs e) {
        if(e.Mode==PowerModes.StatusChange) return;
        OnUi(()=>{sleeping=e.Mode==PowerModes.Suspend;Listen();nextSave=DateTime.MinValue;RunClock();});
    }
    void Session(object s,SessionSwitchEventArgs e) {
        OnUi(()=>{
            if(e.Reason==SessionSwitchReason.SessionLock || e.Reason==SessionSwitchReason.ConsoleDisconnect || e.Reason==SessionSwitchReason.RemoteDisconnect) locked=true;
            if(e.Reason==SessionSwitchReason.SessionUnlock || e.Reason==SessionSwitchReason.ConsoleConnect || e.Reason==SessionSwitchReason.RemoteConnect) locked=false;
            Listen();nextSave=DateTime.MinValue; RunClock();
        });
    }
    void Displays(object s,EventArgs e) {OnUi(()=>Place(false));}
    void Listen() {
        bool active=!prefs.Pause&&!sleeping&&!locked;
        try { input.Listen(active); }
        catch(Exception ex) {active=false;prefs.Pause=true; Warn("无法切换输入统计，已暂停",ex);}
        meter.Switch(DateTime.Now,active);
        card.Status(!active,error!=null);
        tray.Text=active?"KeyPulse · 正在统计":"KeyPulse · 已暂停";
        needsPaint=true;
    }
    void Place(bool reset) {
        Rect screen=SystemParameters.WorkArea;
        double x=prefs.Left,y=prefs.TopY;
        bool visible=false;
        if(!reset&&!double.IsNaN(x)&&!double.IsNaN(y)) {
            var dpi=VisualTreeHelper.GetDpi(card);
            foreach(var display in Forms.Screen.AllScreens) {
                var r=display.WorkingArea;
                if((x+25)*dpi.DpiScaleX>=r.Left && (y+25)*dpi.DpiScaleY>=r.Top && (x+card.Width-20)*dpi.DpiScaleX<=r.Right && (y+card.Height-20)*dpi.DpiScaleY<=r.Bottom) { visible=true; break; }
            }
        }
        card.Left=visible?x:screen.Right-card.Width-10;
        card.Top=visible?y:screen.Top+18;
    }
    void Remember() {prefs.Left=card.Left;prefs.TopY=card.Top;SavePrefs();}
    void ShowCard() { if(!card.IsVisible) card.Show(); Refresh();card.Activate(); }
    void Theme(string mode) {
        prefs.Theme=mode; reports.Dark=Paint.Night(mode);card.SetTheme(reports.Dark);
        if(tray!=null) SavePrefs();
    }
    void Startup(bool value) {
        if(test) return;
        using(var k=Registry.CurrentUser.CreateSubKey(RunKey)) {
            string cmd="\""+Forms.Application.ExecutablePath+"\" --login";
            if(value) { if((string)k.GetValue("KeyPulse")!=cmd) k.SetValue("KeyPulse",cmd); }
            else if(k.GetValue("KeyPulse")!=null) k.DeleteValue("KeyPulse",false);
        }
    }
    void SavePrefs() {needsSave=true;prefs.Save(config);needsSave=false;}
    void Refresh() {
        DateTime t=DateTime.Now; card.Update(meter.Day,meter.Series(t));
        needsPaint=false;minute=Clock.Id(t);
    }
    void Flush() {meter.Pulse(DateTime.Now);meter.Save(); if(needsSave) SavePrefs();}
    void RunClock() {
        DateTime t=DateTime.Now;
        if(error!=null && t<nextRetry && t>nextRetry.AddSeconds(-6)) return;
        try {
            meter.Pulse(t);
            bool changed=minute!=Clock.Id(t);
            if((needsPaint || changed) && (card.IsVisible||test)) Refresh();
            if(t>=nextSave || nextSave>t.AddSeconds(6) || lastFlushMinute!=Clock.Id(t)) {
                meter.Save(); if(needsSave) SavePrefs();
                if(!sleeping&&!locked) reports.Due(t,prefs,SavePrefs,Notify);
                nextSave=t.AddSeconds(5);lastFlushMinute=Clock.Id(t);
                if(error!=null) {error=null;card.Status(!meter.Active,false);tray.Text=meter.Active?"KeyPulse · 正在统计":"KeyPulse · 已暂停";}
            }
        } catch(Exception ex) {
            error=ex.Message;nextRetry=t.AddSeconds(5);nextSave=DateTime.MinValue;
            card.Status(!meter.Active,true); tray.Text="KeyPulse · 保存异常，正在重试";
        }
    }
    void Open(string path) { if(!test) Process.Start(new ProcessStartInfo(path){UseShellExecute=true}); }
    void History() {Flush();Open(reports.History(DateTime.Now,prefs.First));}
    void Preview() {
        Flush();long total; DateTime t=DateTime.Now;
        Open(reports.Write(Clock.Monday(t),t,true,out total));
    }
    void Notify(string path,long total) {
        if(test) return;
        if(toast!=null) toast.Close();
        var win=new Window{Width=345,Height=110,AllowsTransparency=true,WindowStyle=WindowStyle.None,ShowInTaskbar=false,ShowActivated=false,ResizeMode=ResizeMode.NoResize,
            Topmost=true,Background=Brushes.Transparent,FontFamily=Paint.Font,WindowStartupLocation=WindowStartupLocation.Manual,Cursor=System.Windows.Input.Cursors.Hand};
        var screen=SystemParameters.WorkArea;win.Left=screen.Right-win.Width-10;win.Top=screen.Bottom-win.Height-8;
        var stack=new StackPanel();
        stack.Children.Add(new TextBlock{Text="KeyPulse    ·    本周键鼠统计已生成",FontWeight=FontWeights.SemiBold,Foreground=Paint.B(card.Ink),FontSize=15});
        stack.Children.Add(new TextBlock{Text="累计操作 "+Clock.N(total)+" 次　查看详细报告  ›",Margin=new Thickness(0,7,0,0),Foreground=Paint.B(card.Muted),FontSize=13});
        win.Content=new Border{Background=Paint.B(card.Bg),CornerRadius=new CornerRadius(18),Padding=new Thickness(20,16,12,12),Margin=new Thickness(10),Child=stack,Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=12,ShadowDepth=2,Opacity=.2}};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(12)};
        timer.Tick+=(s,e)=>win.Close();win.Closed+=(s,e)=>{timer.Stop();toast=null;};
        win.MouseLeftButtonUp+=(s,e)=>{win.Close();Open(path);};
        win.MouseRightButtonUp+=(s,e)=>win.Close();
        toast=win;win.Show();timer.Start();
    }
    void Item(string text,Action handler) {
        var item=new MenuItem{Header=text,Foreground=Paint.B(card.Ink)};
        item.Click+=(s,e)=>{try{handler();} catch(Exception ex){Warn("操作未完成",ex);}};
        menu.Items.Add(item);
    }
    void Line() {menu.Items.Add(new Separator{Background=Paint.B(card.Highlight),Height=1,Margin=new Thickness(6,4,6,4)});}
    string Mark(bool val,string str) {return (val?"✓   ":"　  ")+str;}
    void TrayClick(object sender, Forms.MouseEventArgs e) {
        if(!quitting && e.Button==Forms.MouseButtons.Left) ShowCard();
    }
    void RequestExit() {
        if(quitting) return;
        try { Flush(); }
        catch(Exception ex) { Warn("统计尚未保存，程序仍在运行。请检查数据目录后重试。",ex); return; }
        quitting=true;
        tray.Visible=false;
        app.Shutdown();
    }
    void ShowMenu() {
        if(menu!=null && menu.IsOpen) return;
        BuildMenu();
        menu.Placement=PlacementMode.MousePoint;
        menu.Opened+=(s,e)=>{var src=PresentationSource.FromVisual(menu) as HwndSource;if(src!=null) SetForegroundWindow(src.Handle);};
        menu.IsOpen=true;
    }
    void BuildMenu() {
        menu=card.Popup();
        UpdateMenu();Line();
        if(error!=null) Item("查看保存异常",()=>MessageBox.Show(error??"已恢复","KeyPulse"));
        Item(card.IsVisible?"收进系统托盘":"显示小组件",()=>{if(card.IsVisible)card.Hide();else ShowCard();});
        Item(prefs.Pause?"恢复统计":"暂停统计",()=>{prefs.Pause=!prefs.Pause;Listen();SavePrefs();Flush();});
        Line(); Item("本周活动预览",Preview);Item("每日历史记录",History);Item("打开周报文件夹",()=>Open(reportsPath));
        Line();
        Item(Mark(prefs.Theme=="System","跟随系统"),()=>Theme("System"));
        Item(Mark(prefs.Theme=="Light","浅色"),()=>Theme("Light"));
        Item(Mark(prefs.Theme=="Dark","深色"),()=>Theme("Dark"));
        Line();
        Item(Mark(prefs.Top,"始终置顶"),()=>{card.Topmost=prefs.Top=!prefs.Top;SavePrefs();card.SendBehindWork();});
        Item(Mark(prefs.Start,"登录时启动"),()=>{Startup(!prefs.Start);prefs.Start=!prefs.Start;SavePrefs();});
        Item("重置窗口位置",()=>{Place(true);Remember();ShowCard();});
        Line(); Item("退出 KeyPulse",RequestExit);
    }
    public void Dispose() {
        quitting=true; tick.Stop();if(updateTimer!=null) updateTimer.Stop();
        SystemEvents.UserPreferenceChanged-=Preference; SystemEvents.PowerModeChanged-=Power;
        SystemEvents.SessionSwitch-=Session;SystemEvents.DisplaySettingsChanged-=Displays;
        tray.Visible=false;tray.MouseClick-=TrayClick;tray.ContextMenu=null;
        tray.Dispose();trayMenu.Dispose();logo.Dispose();input.Dispose();
        try {Flush();} finally {db.Dispose();}
    }
#if TEST
    internal Card View { get {return card;} }
    internal void DemoPause() {prefs.Pause=!prefs.Pause; Listen();SavePrefs();}
    internal Forms.ContextMenu TrayOptions {get{return tray.ContextMenu;}}
    internal bool Exiting {get{return quitting;}}
    internal void TestTrayClick(Forms.MouseButtons button) {TrayClick(tray,new Forms.MouseEventArgs(button,1,0,0,0));}
    internal void DemoTheme() {Theme("Dark");}
    internal void DemoHit() {meter.Hit(DateTime.Now,7,9);needsPaint=true;}
#endif
}
internal static class Program {
    [STAThread] public static void Main(string[] args) {
        bool created; string pending=null;
        string exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
        bool updating=args.Length==2 && args[0]=="--updated";
        using(var evt=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\KeyPulse.Show.1",out created)) {
            if(!created){if(!updating) evt.Set();return;}
            try {
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                app.DispatcherUnhandledException+=(s,e)=>{e.Handled=true; MessageBox.Show(e.Exception.Message,"KeyPulse · 操作异常");};
                using(var host=new Host(app,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KeyPulse"),false)) {
                    var signal=ThreadPool.RegisterWaitForSingleObject(evt,(s,t)=>host.Reveal(),null,-1,false);
                    if(updating) app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,(Action)(()=>{
                        try {Updates.Ready(args[1]);} catch {app.Shutdown();}
                    }));
                    try{app.Run();pending=host.PendingUpdate;}finally{signal.Unregister(null);}
                }
            } catch(Exception ex){Updates.Discard(pending);if(!updating) MessageBox.Show(ex.Message,"KeyPulse · 运行异常",MessageBoxButton.OK,MessageBoxImage.Warning);return;}
        }
        if(pending!=null) Updates.Apply(exe,pending);
    }
}
}
