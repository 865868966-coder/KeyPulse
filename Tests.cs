using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Collections.Generic;
namespace KeyPulse {
internal static class Tests {
    [StructLayout(LayoutKind.Sequential)] struct Registration { public ushort Page,Usage;public uint Flags;public IntPtr Target; }
    [DllImport("user32.dll",SetLastError=true)] static extern uint GetRegisteredRawInputDevices([Out]Registration[] entries,ref uint count,uint size);
    [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr hMenu);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetMenuString(IntPtr hMenu,uint pos,StringBuilder text,int length,uint flags);
    static void CheckCardMenu(Host host,System.Windows.Controls.Border panel) {
        host.View.Activate();
        for(int pass=0;pass<2;pass++) {
            panel.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Right)
                {RoutedEvent=UIElement.MouseRightButtonUpEvent});
            Pump(400);
            var popup=System.Windows.Input.Mouse.Captured as System.Windows.Controls.ContextMenu;
            Assert(host.MenuOpen && popup!=null && popup.PlacementTarget==host.View,
                "card menu stays open with mouse capture after right-click "+pass);
            var toggle=(System.Windows.Controls.MenuItem)popup.Items[1];
            Assert(toggle.Header.ToString().Contains("✓")==(pass==0),"card menu reflects selected setting "+pass);
            toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
            popup.IsOpen=false;
            Pump(150);
            Assert(!host.MenuOpen && System.Windows.Input.Mouse.Captured!=popup,"card menu releases capture "+pass);
        }
    }
    static void CheckTray(Host host) {
        var native=host.TrayOptions;
        var caption=new StringBuilder(80);
        Assert(native!=null && GetMenuItemCount(native.Handle)==1,"one native tray command");
        Assert(GetMenuString(native.Handle,0,caption,caption.Capacity,0x400)>0 && caption.ToString()=="退出 KeyPulse","native exit label");
        for(int i=0;i<8;i++) host.TestTrayClick(System.Windows.Forms.MouseButtons.Right);
        Assert(!host.View.IsVisible && !host.MenuOpen && !host.Exiting && host.UpdateDialog==null,"tray right-click never opens the WPF menu or restores a hidden card");
        host.TestTrayClick(System.Windows.Forms.MouseButtons.Left);
        Assert(host.View.IsVisible && !host.MenuOpen,"left-click restores the card");
        host.TestTrayClick(System.Windows.Forms.MouseButtons.Right);
        Assert(host.View.IsVisible && !host.MenuOpen && !host.Exiting,"right-click does not toggle visible card");
        host.View.Hide();
    }
    static bool Listening() {
        uint size=(uint)Marshal.SizeOf(typeof(Registration)),n=0;
        GetRegisteredRawInputDevices(null,ref n,size);
        if(n==0) return false;
        var list=new Registration[n];
        if(GetRegisteredRawInputDevices(list,ref n,size)==uint.MaxValue) throw new InvalidOperationException("Raw Input query failed");
        return list.Count(x=>x.Page==1 && (x.Usage==2||x.Usage==6) && (x.Flags&0x100)!=0 && x.Target!=IntPtr.Zero)==2;
    }
    static int passed;
    static void Assert(bool ok,string s){if(!ok) throw new Exception(s); Console.WriteLine("OK "+s);passed++;}
    static void Packets() {
        var dec=new Decoder();int m=0,k=0;
        Action<int,int> hit=(a,b)=>{m+=a;k+=b;};
        foreach(ushort x in new ushort[]{1,2,1,2,4,16,64,256,1024,2048,0,0xAA}) dec.Decode(new Packet{Buttons=x},hit);
        Assert(m==6 && k==0,"double, right, middle, sides, release, wheel and movement");
        Action<int,int> key=(code,flags)=>dec.Decode(new Packet{Type=1,Scan=(ushort)code,Flags=(ushort)flags},hit);
        key(29,0);key(46,0);key(46,0);key(46,1);key(29,1);
        Assert(k==2,"Ctrl+C and hold");
        key(29,0);key(42,0);key(31,0);key(31,0);
        Assert(k==5,"Ctrl+Shift+S");
        key(29,2);key(29,2);key(29,3);key(29,2);
        Assert(k==7,"left and right modifier");
        dec.Remove(IntPtr.Zero);key(29,0);key(0xff,0);Assert(k==8,"device removal and invalid scan");
        Assert(Marshal.SizeOf(typeof(Packet))==48 && Marshal.OffsetOf(typeof(Packet),"Buttons").ToInt32()==28,"x64 packet layout");
    }
    static void TimeTests(string dir) {
        string path=Path.Combine(dir,"clock.sqlite");
        var now=new DateTime(2026,12,17,23,59,59,500);
        using(var store=new Store(path)) {
            var meter=new Meter(store,now,true);
            meter.Hit(now,3,5);
            meter.Hit(now.AddSeconds(1),7,11);
            Assert(meter.Day.Sum==18 && meter.Series(now.AddSeconds(1))[58]==8,"midnight reset and rolling trend");
            meter.Switch(now.AddSeconds(1.5),false);meter.Hit(now.AddSeconds(4),8,11);
            meter.Switch(now.AddMinutes(25),true);meter.Pulse(now.AddHours(2));
            Assert(meter.Day.Sum==18 && meter.Series(now.AddHours(2)).Sum()==0,"pause and sleep");
            meter.Save();meter.Save();
            long ms=0;
            store.Read(now.Date,now.AddDays(1),1,(d,c)=>ms+=c.Ms);
            Assert(ms==1500,"split coverage at midnight without phantom time");
        }
        using(var store=new Store(path)) {
            var meter=new Meter(store,now.AddSeconds(1),true);
            Assert(meter.Day.Sum==18 && meter.Series(now.AddSeconds(1)).Sum()==26,"restart and idempotent flush");
            long cols=0;
            store.Query("SELECT count(*),0,0,0 FROM pragma_table_info('minutes') WHERE name IN ('minute','mouse','keys','ms')",(n,a,b,c)=>cols=n);
            Assert(cols==4,"aggregate schema");
        }
    }
    static void ReportTests(string dir) {
        var m=new DateTime(2026,12,14);
        var friday=m.AddDays(4).AddHours(17);
        var pref=new Settings{First=m};
        using(var db=new Store(Path.Combine(dir,"demo.sqlite"))) {
            var rows=new Dictionary<long,Count>();
            for(int w=-1;w<=0;w++)for(int day=0;day<5;day++)for(int h=8;h<=18;h++)for(int i=0;i<60;i++){
                int a=h==10?10:1+(h+day)%4,b=h==15?17:2+(h*day+2)%6;
                rows[Clock.Id(m.AddDays(day+7*w).AddHours(h).AddMinutes(i))]=new Count{Ms=60000,Mouse=a*(2+w),Keys=b*(2+w)};
            }
            rows[Clock.Id(m.AddDays(5))]=new Count{Mouse=111111,Keys=999999,Ms=60000};
            db.Write(rows);
            var report=new Reports(db,dir);
            int notes=0;long snap=0;
            Action<DateTime> run=t=>report.Due(t,pref,()=>pref.Save(Path.Combine(dir,"config.xml")),(f,n)=>{notes++;snap=n;});
            run(friday.AddSeconds(-1));Assert(notes==0,"16:59:59 no report");
            run(friday);run(friday.AddMinutes(30));
            string path=Path.Combine(dir,"KeyPulse-2026-12-14.html");
            string html=File.ReadAllText(path);
            Assert(notes==1&&html.Contains("17:00")&&html.Contains(Clock.N(snap)),"Friday snapshot once");
            pref=Settings.Read(Path.Combine(dir,"config.xml"));run(friday.AddHours(2));
            Assert(notes==1,"no repeat after restart");
            run(m.AddDays(5));run(m.AddDays(6));
            var week=new WeekData(db,m,m.AddDays(5));
            string full=File.ReadAllText(path);
            Assert(full!=html&&full.Contains(Clock.N(week.Total.Sum))&&notes==1&&week.Total.Sum==56640&&week.Total.Mouse==20760&&week.Total.Keys==35880&&week.Total.Sum>snap,"midnight replaces snapshot, excludes weekends");
            Assert(week.Peak(c=>c.Mouse)==10 && week.Peak(c=>c.Keys)==15 && week.Peak(c=>c.Sum)==15,"peak hours");
            Assert(full.Contains("+100.0%") && full.Split(new[]{"class='cell'"},StringSplitOptions.None).Length==121,"weekly comparison and 120 heatmap cells");
            Assert(File.ReadAllText(report.History(m.AddDays(6),m)).Contains("111,111"),"weekend history");
            pref=new Settings{First=m};notes=0;run(m.AddDays(7));run(m.AddDays(8));
            Assert(notes==1&&snap==week.Total.Sum,"offline catchup only once");
            long total;report.Write(m.AddDays(7),m.AddDays(8),true,out total);
            Assert(total==0&&File.ReadAllText(Path.Combine(dir,"本周预览.html")).Contains("暂无可比数据"),"no history and missing coverage");
        }
    }
    static void Render(Card card,string dir,bool dark,double zoom) {
        card.SetTheme(dark);
        var trend=Enumerable.Range(0,60).Select(i=>(long)(Math.Abs(Math.Sin(i*.22))*30+Math.Abs(Math.Sin(i*.7))*17+i%9*3)).ToArray();
        card.Update(new Count{Mouse=3286,Keys=12580},trend);
        var el=(FrameworkElement)card.Content;
        el.Measure(new Size(264,160));el.Arrange(new Rect(0,0,264,160));el.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)(264*zoom),(int)(160*zoom),96*zoom,96*zoom,PixelFormats.Pbgra32);
        var container=(System.Windows.Controls.Grid)el;
        container.Background=Paint.B(dark?"#282834":"#E4E6EE");
        bitmap.Render(el);container.Background=null;var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var f=File.Create(Path.Combine(dir,(dark?"dark":"light")+((int)(zoom*100))+".png"))) encoder.Save(f);
    }
    static void Pump(int ms) {
        var frame=new DispatcherFrame();
        var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
        t.Tick+=(s,e)=>{t.Stop();frame.Continue=false;}; t.Start(); Dispatcher.PushFrame(frame);
    }
    static void Reject(Action a,string label) {
        try {a();}catch(InvalidDataException){Assert(true,label);return;}
        throw new Exception("unexpected acceptance: "+label);
    }
    static void UpdateTests(string dir,string exe) {
        var t=DateTime.UtcNow;
        Assert(Updates.Due(true,0,t)&&!Updates.Due(false,0,t)&&!Updates.Due(true,t.AddHours(-23).Ticks,t)&&Updates.Due(true,t.AddDays(-1).Ticks,t),"check interval and opt-out");
        string config=Path.Combine(dir,"legacy.xml");
        File.WriteAllText(config,"<Settings><Top>false</Top><Pause>true</Pause><Theme>Dark</Theme></Settings>");
        var saved=Settings.Read(config);
        Assert(saved.AutoCheck&&saved.Pause&&saved.Theme=="Dark"&&!saved.Top,"legacy settings migration");
        saved.AvailableTag="v1.3.0";saved.AutoCheck=false;saved.Save(config);
        Assert(!Settings.Read(config).AutoCheck&&Settings.Read(config).AvailableTag=="v1.3.0","update controls persist");
        var payload=File.ReadAllBytes(exe);
        byte[] zip;
        using(var ms=new MemoryStream()) {
            using(var z=new ZipArchive(ms,ZipArchiveMode.Create,true)) {
                using(var f=z.CreateEntry("KeyPulse.exe").Open()) f.Write(payload,0,payload.Length);
                z.CreateEntry("../ignore.txt");
            }
            zip=ms.ToArray();
        }
        string name="KeyPulse-v1.12.0-win-x64.zip";
        string raw="{\"tag_name\":\"v1.12.0\",\"body\":\"test\",\"assets\":[{\"name\":\""+name+"\",\"size\":"+zip.Length+",\"digest\":\"sha256:"+Updates.Hash(zip)+"\",\"browser_download_url\":\""+Updates.Site+"/download/v1.12.0/"+name+"\"}]}";
        Func<string,Release> parse=s=>Updates.Parse(Encoding.UTF8.GetBytes(s),"v1.2.0");
        var r=parse(raw);
        Assert(r.tag_name=="v1.12.0"&&r.body=="test","numeric versions and changelog");
        Assert(parse(raw.Replace("1.12.0","1.2.0"))==null&&parse(raw.Replace("1.12.0","1.1.0"))==null,"no reinstall or downgrade");
        Reject(()=>parse(raw.Replace("github.com","github.com.example.org")),"block foreign origin");
        Reject(()=>parse(raw.Replace("sha256:","md5:")),"require SHA-256");
        Reject(()=>parse(raw.Replace("\"body\"","\"prerelease\":true,\"body\"")),"reject prerelease");
        Reject(()=>parse(raw.Replace("v1.12.0","v../2")),"reject unsafe tag");
        Assert(Updates.Unpack(r,zip).SequenceEqual(payload)&&!File.Exists(Path.Combine(dir,"ignore.txt")),"only extract expected executable");
        zip[0]^=1;Reject(()=>Updates.Unpack(r,zip),"block altered ZIP");
        string target=Path.Combine(dir,"KeyPulse.exe");
        File.WriteAllText(target,"original");
        Reject(()=>Updates.StageBytes(payload,"v1.12.0",target),"reject version mismatch");
        string tmp=Updates.StageBytes(payload,Updates.Current,target);
        Assert(Updates.Swap(target,tmp,x=>false)!=null&&File.ReadAllText(target)=="original"&&!File.Exists(tmp),"restore last version on failed startup");
        tmp=Updates.StageBytes(payload,Updates.Current,target);
        Assert(Updates.Swap(target,tmp,x=>File.ReadAllBytes(x).SequenceEqual(payload))==null&&File.ReadAllBytes(target).SequenceEqual(payload),"successful replacement");
        // Run the real swap logic from an isolated copy of this test executable.
        string runner=Path.Combine(dir,"Runner.exe");
        File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location,runner);
        using(var child=Process.Start(new ProcessStartInfo(runner,"--swap-test"){UseShellExecute=false,CreateNoWindow=true}))
            Assert(child.WaitForExit(15000)&&child.ExitCode==0,"live binary rename, relaunch, readiness and rollback");
    }
    static int TestSwap() {
        string exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
        string candidate=exe+".new";
        File.Copy(exe,candidate);
        if(Updates.Swap(exe,candidate,Updates.LaunchChecked)!=null)return 2;
        string other=Path.Combine(Path.GetDirectoryName(exe),"Failure.exe");
        File.Copy(exe,other);File.Copy(exe,candidate);
        return Updates.Swap(other,candidate,Updates.LaunchChecked)!=null && File.Exists(other)?0:3;
    }
    [STAThread] public static int Main(string[] args) {
        try{
            if(args[0]=="--online"){Updates.OnlineProbe();return 0;}
            if(args[0]=="--updated"){
                if(Path.GetFileName(System.Reflection.Assembly.GetExecutingAssembly().Location)=="Failure.exe")return 1;
                Updates.Ready(args[1]);Thread.Sleep(1400);return 0;
            }
            if(args[0]=="--swap-test")return TestSwap();
            string dir=Path.Combine(args[0],"checks-"+DateTime.Now.ToString("yyyyMMddHHmmssfff"));Directory.CreateDirectory(dir);
            Console.WriteLine(dir);
            Packets();TimeTests(dir);ReportTests(dir);UpdateTests(dir,args[1]);
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
            using(var host=new Host(app,dir,true)){
                Assert(!host.View.Topmost && Listening(),"input registration without pinning");
                foreach(bool dark in new[]{false,true})foreach(double z in new[]{1,1.25,1.5,2})Render(host.View,dir,dark,z);
                var context=host.Options;
                var option=(System.Windows.Controls.MenuItem)context.Items[0];
                context.ApplyTemplate();
                context.Measure(new Size(480,650));context.Arrange(new Rect(new Point(0,0),context.DesiredSize));
                option.ApplyTemplate();
                Assert(context.Template!=null&&option.ActualWidth>0,"full WPF menu layout");
                Assert(context.Items.OfType<System.Windows.Controls.Separator>().Count()>=4 &&
                    context.Items.OfType<System.Windows.Controls.MenuItem>().All(m=>m.ActualWidth>0 && m.Style!=null),"all menu items render alongside separators");
                Assert(((System.Windows.Controls.MenuItem)context.Items[context.Items.Count-1]).Header.ToString()=="退出 KeyPulse","full card menu retains exit");
                host.DemoTheme();
                host.View.Topmost=false;host.View.Left=-30000;host.View.Top=-30000;
                host.View.Show();Pump(350);
                var frame=(System.Windows.Controls.Grid)host.View.Content;
                var panel=(System.Windows.Controls.Border)frame.Children[0];
                Assert(host.View.IsVisible && Math.Abs(panel.ActualWidth-240)<1 && Math.Abs(panel.ActualHeight-136)<1,"shown 240x136 client");
                CheckCardMenu(host,panel);
                var idle=Process.GetCurrentProcess();
                TimeSpan baseline=idle.TotalProcessorTime;
                var timer=Stopwatch.StartNew(); Pump(5500);timer.Stop();idle.Refresh();
                Console.WriteLine("Offscreen shown CPU = {0:F3}% ({1} logical CPUs)",100*(idle.TotalProcessorTime-baseline).TotalSeconds/timer.Elapsed.TotalSeconds/Environment.ProcessorCount,Environment.ProcessorCount);
                var surface=(System.Windows.Controls.Canvas)panel.Child;
                var controls=surface.Children.OfType<System.Windows.Controls.Canvas>().Single();
                var update=surface.Children.OfType<System.Windows.Controls.Button>().Single();
                Assert((string)update.Content=="检查更新" && update.IsVisible && update.ActualWidth>=60 && update.ActualHeight>=24,"visible direct update button");
                Assert(controls.Children.Count==2 && controls.Children.OfType<System.Windows.Controls.Border>().All(x=>!x.ToolTip.ToString().Contains("菜单")),"only theme and hide icon controls");
                var opts=host.Options;
                var first=(System.Windows.Controls.MenuItem)opts.Items[0];
                Assert(first.Header.ToString().StartsWith("检查更新") && first.Header.ToString().Contains(Updates.Current),"update is first context action with current version");
                int requests=0;
                host.Probe=()=>{Interlocked.Increment(ref requests);return null;};
                Action press=()=>update.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                press();var opened=host.UpdateDialog;press();Pump(350);
                Console.WriteLine("Panel result: {0}, requests: {1}, menu open: {2}",host.Result,requests,host.MenuOpen);
                Assert(opened!=null && opened.IsVisible && host.UpdateDialog==opened && !host.MenuOpen && requests==1 && host.Result=="已是最新版本","repeated clicks only show one result, no menu");
                first.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
                Assert(host.UpdateDialog==opened && requests==1 && app.Windows.OfType<Window>().Count(x=>x.Title=="KeyPulse · 软件更新")==1,"menu reuses update dialog");
                opened.Close();host.Probe=()=>new Release{tag_name="v1.3.0",body="example"};press();Pump(350);
                Assert(host.Result=="发现新版本 v1.3.0" && surface.Children.OfType<System.Windows.Shapes.Ellipse>().Count(x=>x.IsVisible)==2,"new version badge beside button");
                host.UpdateDialog.Close();host.Probe=()=>null;press();Pump(350);host.UpdateDialog.Close();
                Assert(host.UpdateDialog==null && surface.Children.OfType<System.Windows.Shapes.Ellipse>().Count(x=>x.IsVisible)==1,"closing dialog and clearing badge");
                var hide=controls.Children.OfType<System.Windows.Controls.Border>().Single(x=>x.ToolTip.ToString().StartsWith("隐藏"));
                hide.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonUpEvent});
                Assert(!host.View.IsVisible && Listening(),"minus hides without stopping");
                host.View.Show(); Pump(100);Assert(host.View.IsVisible&&!host.View.Topmost,"restore stays unpinned");host.View.Hide();
                CheckTray(host);
                host.View.Left=112;host.View.Top=118;host.View.Position();
                Assert(Listening()&&!host.View.IsVisible,"hidden background sink for both devices");
                host.DemoPause();Assert(!Listening(),"pause unregisters both devices");host.DemoHit();
                host.DemoPause();Assert(Listening(),"resume re-registers keyboard and mouse");host.DemoHit();Pump(500);
                var p=Process.GetCurrentProcess();TimeSpan start=p.TotalProcessorTime;
                var sw=Stopwatch.StartNew(); Pump(5200);sw.Stop();p.Refresh();
                Console.WriteLine("Hidden idle CPU = {0:F3}% ({1} logical CPUs)",100*(p.TotalProcessorTime-start).TotalSeconds/sw.Elapsed.TotalSeconds/Environment.ProcessorCount,Environment.ProcessorCount);
                host.DemoHit();
                host.TrayOptions.MenuItems[0].PerformClick();
                Assert(host.Exiting,"tray exit triggers application shutdown");
                using(var verify=new Store(Path.Combine(dir,"Activity.sqlite"))) {
                    Assert(new Meter(verify,DateTime.Now,true).Day.Sum==32,"exit flushes pending counts before disposal");
                }
            }
            Assert(!Listening(),"shutdown releases input registrations");
            var set=Settings.Read(Path.Combine(dir,"Settings.xml"));
            Assert(set.Theme=="Dark" && !set.Pause && set.Left==112 && set.TopY==118,"theme, pause and position persist");
            using(var db=new Store(Path.Combine(dir,"Activity.sqlite"))) {
                var meter=new Meter(db,DateTime.Now,true); Assert(meter.Day.Sum==32,"hidden count, paused ignored, saved on exit");
            }
            app.Shutdown();
            Console.WriteLine("PASS "+passed);return 0;
        }catch(Exception ex){ Console.Error.WriteLine(ex);return 1; }
    }
}
}
