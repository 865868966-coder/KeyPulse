using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Serialization;

namespace KeyPulse {
internal static class Clock {
    public static DateTime Min(DateTime t) { return new DateTime(t.Ticks - t.Ticks % TimeSpan.TicksPerMinute); }
    public static DateTime Monday(DateTime t) { return t.Date.AddDays(-(((int)t.DayOfWeek+6)%7)); }
    public static string Day(DateTime t) { return t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
    public static long Id(DateTime t) { return t.Ticks / TimeSpan.TicksPerMinute; }
    public static string N(long n) { return n.ToString("N0", CultureInfo.InvariantCulture); }
    public static string Week(DateTime d) { return "周"+"日一二三四五六"[(int)d.DayOfWeek]; }
    public static void Atomic(string path,string data) {
        string temp=path+".tmp";
        File.WriteAllText(temp,data,new UTF8Encoding(false));
        if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
    }
}
public sealed class Settings {
    public bool Top = false, Pause, Start = true;
    public bool AutoCheck=true;
    public long LastCheckUtc;
    public string AvailableTag;
    public string Theme = "System";
    public double Left = double.NaN, TopY = double.NaN;
    public DateTime First = DateTime.Today;
    public DateTime Next, Announced;
    public static Settings Read(string file) {
        if(!File.Exists(file)) return new Settings();
        using(var f=File.OpenRead(file)) return (Settings)new XmlSerializer(typeof(Settings)).Deserialize(f);
    }
    public void Save(string file) {
        var s=new StringBuilder();
        using(var xml=System.Xml.XmlWriter.Create(s,new System.Xml.XmlWriterSettings { OmitXmlDeclaration=true,Indent=true }))
            new XmlSerializer(typeof(Settings)).Serialize(xml,this);
        Clock.Atomic(file,s.ToString());
    }
}
internal sealed class Count {
    public long Mouse,Keys,Ms;
    public long Sum { get { return Mouse+Keys; } }
    public bool Seen { get { return Ms>0 || Sum>0; } }
    public void Add(Count x) { Mouse+=x.Mouse; Keys+=x.Keys; Ms+=x.Ms; }
}

// The only persistent activity records are local minute totals and observed duration.
internal sealed class Store : IDisposable {
    const string Lib="winsqlite3.dll";
    [DllImport(Lib,CharSet=CharSet.Unicode)] static extern int sqlite3_open16(string name,out IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_busy_timeout(IntPtr db,int ms);
    [DllImport(Lib,CharSet=CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int len,out IntPtr stmt,IntPtr tail);
    [DllImport(Lib)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib)] static extern long sqlite3_column_int64(IntPtr stmt,int n);
    [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr stmt);
    IntPtr db;
    void Check(int rc) {
        if(rc!=0) throw new IOException("SQLite "+rc+" · "+(db==IntPtr.Zero?"无法打开数据库":Marshal.PtrToStringUni(sqlite3_errmsg16(db))));
    }
    public Store(string path) {
        Check(sqlite3_open16(path,out db));
        Check(sqlite3_busy_timeout(db,750));
        Query("CREATE TABLE IF NOT EXISTS minutes(minute INTEGER PRIMARY KEY, mouse INTEGER NOT NULL, keys INTEGER NOT NULL, ms INTEGER NOT NULL)",null);
    }
    public void Query(string sql,Action<long,long,long,long> row) {
        IntPtr st;
        Check(sqlite3_prepare16_v2(db,sql,-1,out st,IntPtr.Zero));
        try {
            int rc;
            while((rc=sqlite3_step(st))==100) if(row!=null)
                row(sqlite3_column_int64(st,0),sqlite3_column_int64(st,1),sqlite3_column_int64(st,2),sqlite3_column_int64(st,3));
            if(rc!=101) Check(rc);
        } finally { sqlite3_finalize(st); }
    }
    public void Write(Dictionary<long,Count> pending) {
        if(pending.Count==0) return;
        Query("BEGIN IMMEDIATE",null);
        try {
            foreach(var p in pending) {
                Count c=p.Value;
                Query(String.Format(CultureInfo.InvariantCulture,
                    "INSERT INTO minutes VALUES({0},{1},{2},min(60000,{3})) ON CONFLICT(minute) DO UPDATE SET mouse=mouse+excluded.mouse,keys=keys+excluded.keys,ms=min(60000,ms+excluded.ms)",
                    p.Key,c.Mouse,c.Keys,c.Ms),null);
            }
            Query("COMMIT",null);
            pending.Clear();
        } catch { try { Query("ROLLBACK",null); } catch {} throw; }
    }
    public void Read(DateTime from,DateTime until,int span,Action<DateTime,Count> accept) {
        string k="(minute/"+span+")*"+span;
        Query("SELECT "+k+",sum(mouse),sum(keys),sum(ms) FROM minutes WHERE minute>="+Clock.Id(from)+" AND minute<"+Clock.Id(until)+" GROUP BY 1 ORDER BY 1",
            (id,m,b,t)=>accept(new DateTime(id*TimeSpan.TicksPerMinute),new Count{Mouse=m,Keys=b,Ms=t}));
    }
    public void Dispose() { if(db!=IntPtr.Zero) {sqlite3_close(db); db=IntPtr.Zero;} }
}
internal sealed class Meter {
    readonly Store data;
    readonly Dictionary<long,Count> dirty=new Dictionary<long,Count>();
    readonly Dictionary<long,long> recent=new Dictionary<long,long>();
    DateTime last;
    public Count Day=new Count();
    public DateTime Date;
    public bool Active;
    public Meter(Store store,DateTime now,bool active) {
        data=store; last=now; Active=active; Reload(now);
    }
    void Reload(DateTime t) {
        Date=t.Date; Day=new Count(); recent.Clear();
        data.Read(Date,Date.AddDays(1),1440,(d,c)=>Day.Add(c));
        data.Read(t.AddMinutes(-59),t.AddMinutes(1),1,(d,c)=>recent[Clock.Id(d)]=c.Sum);
        foreach(var p in dirty) {
            if(p.Key>=Clock.Id(Date)&&p.Key<Clock.Id(Date.AddDays(1))) Day.Add(p.Value);
            if(p.Key>=Clock.Id(t)-59 && p.Key<=Clock.Id(t)) recent[p.Key]=Value(p.Key)+p.Value.Sum;
        }
    }
    long Value(long id) { long x; return recent.TryGetValue(id,out x)?x:0; }
    Count Bucket(long id) {
        Count c; if(!dirty.TryGetValue(id,out c)) dirty[id]=c=new Count();
        return c;
    }
    public void Pulse(DateTime t) {
        // Skip time gaps (sleep, stopped message pump or clock changes).
        if(Active && t>last && (t-last).TotalMilliseconds<=2000) {
            long a=last.Ticks/10000,b=t.Ticks/10000;
            while(a<b) {
                long next=Math.Min((a/60000+1)*60000,b);
                Bucket(a/60000).Ms+=next-a; a=next;
            }
        }
        if(t.Date!=Date || t<last || (t-last).TotalMinutes>=60) Reload(t);
        else if(Clock.Id(last)!=Clock.Id(t)) {
            for(long i=Clock.Id(last)-59;i<Clock.Id(t)-59;i++) recent.Remove(i);
        }
        last=t;
    }
    public void Hit(DateTime t,int mouse,int keys) {
        if(!Active || mouse+keys==0) return;
        if(t.Date!=Date || Clock.Id(t)!=Clock.Id(last)) Pulse(t);
        long id=Clock.Id(t);
        Count c=Bucket(id); c.Mouse+=mouse; c.Keys+=keys;
        Day.Mouse+=mouse; Day.Keys+=keys; recent[id]=Value(id)+mouse+keys;
    }
    public void Switch(DateTime t,bool active) { Pulse(t); Active=active; }
    public long[] Series(DateTime t) {
        long[] s=new long[60];
        for(int i=0;i<60;i++) s[i]=Value(Clock.Id(t)-59+i);
        return s;
    }
    public void Save() { data.Write(dirty); }
}
}
