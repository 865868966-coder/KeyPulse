using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace KeyPulse {
internal class WeekData {
    public readonly Count[,] Hours=new Count[5,24];
    public readonly Count[] Days=new Count[5],ByHour=new Count[24];
    public readonly Count Total=new Count();
    public int DaysSeen,Best=-1;
    public WeekData(Store store,DateTime monday,DateTime end) {
        for(int i=0;i<5;i++){
            Days[i]=new Count();
            for(int j=0;j<24;j++) Hours[i,j]=new Count();
        }
        for(int j=0;j<24;j++) ByHour[j]=new Count();
        store.Read(monday,end,60,(d,c)=>{
            int i=(d.Date-monday).Days;
            if(i>=5) return;
            Hours[i,d.Hour]=c; Days[i].Add(c); ByHour[d.Hour].Add(c); Total.Add(c);
        });
        for(int i=0;i<5;i++) {
            if(Days[i].Seen) DaysSeen++;
            if(Days[i].Sum>0 && (Best<0 || Days[i].Sum>Days[Best].Sum)) Best=i;
        }
    }
    public int Peak(Func<Count,long> pick) {
        int best=-1;
        for(int h=0;h<24;h++) if(pick(ByHour[h])>0 && (best<0 || pick(ByHour[h])>pick(ByHour[best]))) best=h;
        return best;
    }
    public string Change(WeekData old) {
        if(old.Total.Sum==0 || DaysSeen<1) return "暂无可比数据";
        for(int i=0;i<5;i++) {
            long a=Days[i].Ms,b=old.Days[i].Ms;
            if(a==0 || b==0 || Math.Min(a,b)<.8*Math.Max(a,b)) return "暂无可比数据";
        }
        double change=(Total.Sum-old.Total.Sum)*100.0/old.Total.Sum;
        return "较上周同期 "+change.ToString("+0.0;-0.0;0.0",CultureInfo.InvariantCulture)+"%";
    }
}
internal class Reports {
    readonly Store data;
    readonly string dir;
    public bool Dark;
    public Reports(Store db,string folder) { data=db; dir=folder; Directory.CreateDirectory(dir); }
    static string Format(string s,params object[] args) {return String.Format(CultureInfo.InvariantCulture,s,args);}
    static string N(long n) { return Clock.N(n); }
    static string Duration(long ms) {
        if(ms==0) return "未采集";
        if(ms<60000) return "不足 1 分钟";
        return (ms>=3600000?ms/3600000+" 小时 ":"")+ms/60000%60+" 分钟";
    }
    static string Span(int h) {return Format("{0:00}:00–{1:00}:00",h,h+1);}
    static string Number(Count c,long x) {return c.Seen?N(x):"—";}
    StringBuilder Page(string title) {
        string css;
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("style.css"))) css=reader.ReadToEnd();
        return new StringBuilder("<!doctype html><html lang='zh-CN'><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>"+title+" · KeyPulse</title><style>"+css+"</style><body class='"+(Dark?"dark":"")+"'><main>"+
            "<header><div class='brand'><svg viewBox='0 0 36 36'><defs><linearGradient id='g' x2='1' y2='1'><stop stop-color='#007aff'/><stop offset='1' stop-color='#af52de'/></linearGradient></defs><rect width='36' height='36' rx='10' fill='url(#g)'/><path d='M6 19h5l4-10 6 18 4-10h5' fill='none' stroke='white' stroke-linecap='round' stroke-linejoin='round' stroke-width='2.8'/></svg> KeyPulse</div><button onclick=\"document.body.classList.toggle('dark')\">切换明暗</button></header>");
    }
    static string Tile(string label,string num,string sub,string color) {
        return "<div class='tile'><small>"+label+"</small><div class='big "+color+"'>"+num+"</div><small>"+sub+"</small></div>";
    }
    static string Row(string day,Count c) {
        return Format("<tr><td>{0}</td><td>{1}</td><td>{2}</td><td>{3}</td><td>{4}</td></tr>",day,Number(c,c.Mouse),Number(c,c.Keys),Number(c,c.Sum),Duration(c.Ms));
    }
    const string Table="<div class='scroll'><table><thead><tr><th>日期</th><th>鼠标点击</th><th>键盘按下</th><th>合计</th><th>已采集时长</th></tr></thead><tbody>";
    const string End="</table></div>";
    const string Footer="<footer>仅统计程序开启并正常采集的时段。关机、休眠、锁屏、暂停和退出期间不补算。破折号表示没有记录，零表示已采集且没有操作。<br>KeyPulse　·　数据保存在本机</footer></main></body></html>";
    public string History(DateTime now,DateTime first) {
        var days=new Dictionary<DateTime,Count>();
        data.Read(first.Date,now.Date.AddDays(1),1440,(d,c)=>days[d]=c);
        var b=Page("每日记录");
        b.Append("<h1>每日记录</h1><p class='sub'>包含周末　·　截至 "+now.ToString("yyyy.MM.dd HH:mm")+"</p><section>"+Table);
        for(var d=now.Date;d>=first.Date;d=d.AddDays(-1)) {
            Count c; if(!days.TryGetValue(d,out c)) c=new Count();
            b.Append(Row(Clock.Day(d)+"　"+Clock.Week(d),c));
        }
        b.Append("</tbody>"+End+"</section>"+Footer);
        string path=Path.Combine(dir,"每日记录.html"); Clock.Atomic(path,b.ToString()); return path;
    }
    static string Bars(WeekData w) {
        var s=new StringBuilder("<section><div class='row'><h2>每日活动</h2><div class='legend'><span><i class='dot blue'></i>鼠标</span><span><i class='dot purple'></i>键盘</span></div></div><div class='scroll'><svg class='chart' viewBox='0 0 550 235' role='img' aria-label='每日分组柱状图'>");
        long max=1; foreach(var c in w.Days) max=Math.Max(max,Math.Max(c.Mouse,c.Keys));
        double step=Math.Pow(10,Math.Floor(Math.Log10(max)));
        long tick=(long)Math.Max(1,Math.Ceiling(Math.Ceiling(max/step*2)*step/8));
        for(int i=0;i<=4;i++) {
            int y=199-43*i;
            s.Append(Format("<path d='M68 {0}H545' stroke='var(--line)'/><text x='60' y='{1}' text-anchor='end'>{2}</text>",y,y+4,N(tick*i)));
        }
        for(int i=0;i<5;i++) {
            var c=w.Days[i]; int x=117+95*i;
            for(int k=0;k<2;k++){
                long n=k==0?c.Mouse:c.Keys; double h=n*43.0/tick;
                if(n>0) s.Append(Format("<rect x='{0}' y='{1:0.##}' width='23' height='{2:0.##}' rx='5' fill='var(--{3})'><title>周{4} · {5} {6}</title></rect>",x-26+k*29,199-h,h,k==0?"blue":"purple","一二三四五"[i],k==0?"鼠标":"键盘",N(n)));
            }
            if(c.Sum==0) s.Append(Format("<text x='{0}' y='188' text-anchor='middle'>{1}</text>",x,c.Seen?"0":"—"));
            s.Append(Format("<text x='{0}' y='224' text-anchor='middle'>周{1}</text>",x,"一二三四五"[i]));
        }
        return s.Append("</svg></div></section>").ToString();
    }
    static string Heat(WeekData w) {
        long max=1;foreach(var c in w.Hours) max=Math.Max(max,c.Sum);
        var s=new StringBuilder("<section><div class='row'><h2>活跃时段</h2><small>颜色越深，操作越多　·　斜线表示未采集</small></div><div class='scroll'><svg class='chart heat' viewBox='0 0 1008 209' role='img' aria-label='每小时操作次数'><defs><pattern id='empty' patternUnits='userSpaceOnUse' width='6' height='6'><path d='M0 6L6 0' stroke='var(--line)' stroke-width='2'/></pattern></defs>");
        for(int h=0;h<24;h++) s.Append(Format("<text x='{0}' y='16' text-anchor='middle'>{1:00}</text>",65+h*40,h));
        for(int i=0;i<5;i++) {
            s.Append(Format("<text x='3' y='{0}'>周{1}</text>",48+i*36,"一二三四五"[i]));
            for(int h=0;h<24;h++) {
                Count c=w.Hours[i,h];
                s.Append(Format("<rect class='cell' x='{0}' y='{1}' width='36' height='32' rx='6' fill='{2}' fill-opacity='{3:0.###}'><title>周{4} {5} · {6} · {7}</title></rect>",
                    47+h*40,27+i*36,c.Seen?"var(--blue)":"url(#empty)",c.Seen?.07+.93*Math.Sqrt((double)c.Sum/max):1,"一二三四五"[i],Span(h),c.Seen?N(c.Sum)+" 次":"—",Duration(c.Ms)));
            }
        }
        return s.Append("</svg></div><small>悬停色块可查看该小时的操作总数和采集时长。</small></section>").ToString();
    }
    static string PeakRow(WeekData w,string label,Func<Count,long> pick,string color) {
        int h=w.Peak(pick);
        return "<div class='row'><div><small>"+label+"</small><b>"+(h<0?"—":Span(h))+"</b></div><strong class='"+color+"'>"+(h<0?"—":N(pick(w.ByHour[h]))+" 次")+"</strong></div>";
    }
    public string Write(DateTime monday,DateTime until,bool preview,out long total) {
        var end=monday.AddDays(5);
        if(until>end) until=end;
        DateTime rangeEnd=preview && until<end?Clock.Min(until).AddMinutes(1):until;
        var w=new WeekData(data,monday,rangeEnd);
        var old=new WeekData(data,monday.AddDays(-7),rangeEnd.AddDays(-7));
        total=w.Total.Sum;
        string range=monday.ToString("yyyy.MM.dd")+" – "+monday.AddDays(4).ToString("MM.dd");
        var b=Page("活动周报 "+range);
        b.Append("<div class='row'><h1>活动周报</h1><span class='tag'>"+(until==end?"全周汇总":(preview?"实时预览":"周五快照")+" · 截至 "+until.ToString("MM/dd HH:mm"))+"</span></div><p class='sub'>"+range+"　·　周一至周五</p><div class='tiles'>");
        b.Append(Tile("总操作次数",Number(w.Total,total),w.Change(old),""));
        b.Append(Tile("鼠标点击",Number(w.Total,w.Total.Mouse),"含中键及侧键","blue"));
        b.Append(Tile("键盘按下",Number(w.Total,w.Total.Keys),"长按计一次","purple"));
        b.Append(Tile("工作日日均",w.DaysSeen==0?"—":N((long)Math.Round((double)total/w.DaysSeen,MidpointRounding.AwayFromZero)),"按有记录的 "+w.DaysSeen+" 天计算",""));
        b.Append("</div><div class='columns'>"+Bars(w)+"<section class='peaks'><h2>活动高峰</h2>");
        b.Append(PeakRow(w,"合计高峰",c=>c.Sum,"")+PeakRow(w,"鼠标高峰",c=>c.Mouse,"blue")+PeakRow(w,"键盘高峰",c=>c.Keys,"purple"));
        b.Append("<div class='row'><div><small>最活跃工作日</small><b>"+(w.Best<0?"—":Clock.Week(monday.AddDays(w.Best)))+"</b></div><strong>"+(w.Best<0?"—":N(w.Days[w.Best].Sum)+" 次")+"</strong></div></section></div>");
        b.Append(Heat(w)+"<section><h2>工作日明细</h2>"+Table);
        for(int i=0;i<5;i++){
            DateTime d=monday.AddDays(i);
            b.Append(Row(Clock.Week(d)+"　"+d.ToString("MM/dd")+(d>=until?"　未到":""),
                w.Days[i]));
        }
        b.Append("</tbody><tfoot>"+Row("总计",w.Total)+"</tfoot>"+End+"<small>高峰按相同钟点跨日求和，并列取最早。两周每天均有记录、同日采集时长相差不超过较长时长的 20% 且上周合计非零时显示环比。</small></section>"+Footer);
        string path=Path.Combine(dir,preview?"本周预览.html":"KeyPulse-"+Clock.Day(monday)+".html");
        Clock.Atomic(path,b.ToString()); return path;
    }
    public void Due(DateTime now,Settings prefs,Action save,Action<string,long> notify) {
        var m=prefs.Next==default(DateTime)?Clock.Monday(prefs.First):prefs.Next;
        string latest=null; long n=0;
        while(now>=m.AddDays(4).AddHours(17)) {
            bool final=now>=m.AddDays(5);
            bool announce=prefs.Announced<m;
            if(!announce&&!final) break;
            string file=Write(m,final?m.AddDays(5):m.AddDays(4).AddHours(17),false,out n);
            if(announce) { latest=file; prefs.Announced=m; }
            prefs.Next=final?m.AddDays(7):m;
            save();
            if(!final) break;
            m=prefs.Next;
        }
        if(latest!=null) notify(latest,n);
    }
}
}
