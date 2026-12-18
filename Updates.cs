using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace KeyPulse {
#pragma warning disable 0649 // DataContractJsonSerializer populates the release fields.
[DataContract]
internal sealed class Package {
    [DataMember] public string name;
    [DataMember] public string browser_download_url;
    [DataMember] public string digest;
    [DataMember] public long size;
}
[DataContract]
internal sealed class Release {
    [DataMember] public string tag_name;
    [DataMember] public bool draft;
    [DataMember] public bool prerelease;
    [DataMember] public string body;
    [DataMember] public Package[] assets;
    public Package File;
}
#pragma warning restore 0649
internal static class Updates {
    const string Repo="865868966-coder/KeyPulse";
    public const string Site="https://github.com/"+Repo+"/releases";
    const string Api="https://api.github.com/repos/"+Repo+"/releases/latest";
    public static readonly string Current="v"+Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
    const int MaxArchive=16*1024*1024;
    static Version VersionOf(string tag) {
        Version v;
        if(tag==null || tag.Length>20 || !Regex.IsMatch(tag,@"\Av[0-9]+\.[0-9]+\.[0-9]+\z") ||
           !Version.TryParse(tag.Substring(1),out v) || "v"+v.ToString()!=tag) throw new InvalidDataException("无法识别正式版本号。");
        return v;
    }
    public static bool Newer(string tag,string current) { return VersionOf(tag)>VersionOf(current); }
    public static bool Due(bool auto,long last,DateTime utc) {
        return auto && (last<=0 || last>utc.Ticks || utc.Ticks-last>=TimeSpan.TicksPerDay);
    }
    public static Release Parse(byte[] input,string current) {
        Release r;
        using(var stream=new MemoryStream(input))
            r=(Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(stream);
        if(r==null||r.prerelease||r.draft) throw new InvalidDataException("未找到正式版本。");
        if(!Newer(r.tag_name,current)) return null;
        string file="KeyPulse-"+r.tag_name+"-win-x64.zip";
        var assets=(r.assets??new Package[0]).Where(x=>x!=null&&x.name==file).ToArray();
        if(assets.Length!=1) throw new InvalidDataException("此版本暂未提供完整的 Windows x64 下载包。");
        r.File=assets[0];
        if(r.File.browser_download_url!=Site+"/download/"+r.tag_name+"/"+file ||
            r.File.size<=0 || r.File.size>MaxArchive ||
            !Regex.IsMatch(r.File.digest??"",@"\Asha256:[0-9a-fA-F]{64}\z"))
            throw new InvalidDataException("安装包地址、大小或 SHA-256 校验信息不完整。");
        return r;
    }
    static byte[] Limited(Stream source,int max) {
        using(var ms=new MemoryStream()) {
            byte[] buf=new byte[32768];int n;
            while((n=source.Read(buf,0,buf.Length))>0) {
                if(ms.Length+n>max) throw new InvalidDataException("文件超出大小限制。");
                ms.Write(buf,0,n);
            }
            return ms.ToArray();
        }
    }
    static byte[] Fetch(string url,int max,bool asset) {
        Uri uri=new Uri(url);
        for(int i=0;i<4;i++){
            if(uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo!=""||
                (i>0 && (!asset || (uri.Host!="release-assets.githubusercontent.com" &&
                  uri.Host!="objects.githubusercontent.com" && uri.Host!="github.com"))))
                throw new InvalidDataException("更新地址不可信。");
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.UserAgent="KeyPulse/"+Current.Substring(1); req.AllowAutoRedirect=false;
            req.Timeout=asset?30000:12000;req.ReadWriteTimeout=req.Timeout;
            req.Accept=asset?"application/octet-stream":"application/vnd.github+json";
            using(var resp=(HttpWebResponse)req.GetResponse()) {
                int status=(int)resp.StatusCode;
                if(status>=300&&status<=399 && resp.Headers["Location"]!=null){
                    uri=new Uri(uri,resp.Headers["Location"]);continue;
                }
                if(status!=200 || resp.ContentLength>max) throw new InvalidDataException("下载未完成。");
                using(var body=resp.GetResponseStream()) return Limited(body,max);
            }
        }
        throw new InvalidDataException("下载跳转过多。");
    }
#if TEST
    public static void OnlineProbe() {
        var bytes=Fetch(Api,1024*1024,false);
        var r=Parse(bytes,"v0.0.0");
        Console.WriteLine("Production API: "+r.tag_name+"; update required: "+(Parse(bytes,Current)!=null));
        byte[] payload=Unpack(r,Fetch(r.File.browser_download_url,(int)r.File.size,true));
        Console.WriteLine("Verified official ZIP; EXE SHA-256: "+Hash(payload));
    }
#endif
    public static Release Check() {return Parse(Fetch(Api,1024*1024,false),Current);}
    public static string Hash(byte[] bytes) {
        using(var h=SHA256.Create()) return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    public static byte[] Unpack(Release r,byte[] archive) {
        if(archive.LongLength!=r.File.size || !String.Equals("sha256:"+Hash(archive),r.File.digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("安装包校验失败，原程序未改动。");
        using(var zip=new ZipArchive(new MemoryStream(archive),ZipArchiveMode.Read)) {
            var entries=zip.Entries.Where(x=>x.FullName=="KeyPulse.exe").ToArray();
            if(entries.Length!=1||entries[0].Length<=0||entries[0].Length>32*1024*1024)
                throw new InvalidDataException("安装包中缺少唯一的 KeyPulse.exe。");
            using(var s=entries[0].Open()) return Limited(s,32*1024*1024);
        }
    }
    public static string Stage(Release r,string exe) {
        var bytes=Unpack(r,Fetch(r.File.browser_download_url,(int)r.File.size,true));
        return StageBytes(bytes,r.tag_name,exe);
    }
    public static string StageBytes(byte[] bytes,string tag,string exe) {
        string path=exe+"."+Guid.NewGuid().ToString("N")+".pending";
        try {
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                output.Write(bytes,0,bytes.Length);output.Flush(true);
            }
            var asm=AssemblyName.GetAssemblyName(path);
            if(asm.Name!="KeyPulse" || "v"+asm.Version.ToString(3)!=tag || asm.ProcessorArchitecture!=ProcessorArchitecture.Amd64)
                throw new InvalidDataException("安装包内的程序名称、版本或架构不符。");
            return path;
        } catch {Discard(path);throw;}
    }
    public static void Discard(string path) {
        if(path!=null) try {File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public static string Error(Exception ex) {
        if(ex is WebException) return "无法连接 GitHub 或请求受限。请稍后重试。";
        if(ex is UnauthorizedAccessException) return "当前目录不可写。请把程序放进自己的可写文件夹。";
        if(ex is InvalidDataException) return ex.Message;
        return "更新未完成，请检查网络、磁盘空间和文件夹权限。";
    }
    // Only launch the program in its original location. No scripts or elevated commands.
    static Process Launch(string exe,string args) {
        return Process.Start(new ProcessStartInfo(exe,args){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)});
    }
    static string ReadyName(string id){return @"Local\KeyPulse.Ready."+id;}
    public static void Ready(string id) {
        Guid g; if(!Guid.TryParseExact(id,"N",out g)) return;
        using(var e=EventWaitHandle.OpenExisting(ReadyName(id))) e.Set();
    }
    public static bool LaunchChecked(string exe) {
        string id=Guid.NewGuid().ToString("N");
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,ReadyName(id)))
        using(var child=Launch(exe,"--updated "+id)) {
            for(int i=0;i<150;i++){
                if(child.HasExited) return false;
                if(ready.WaitOne(200)) return !child.WaitForExit(750);
            }
            if(!child.HasExited) {child.Kill();child.WaitForExit(5000);}
            return false;
        }
    }
    // The old process has released its database and single-instance handle.
    // Rename on the same volume. Retain the old executable until a future launch.
    public static string Swap(string exe,string staged,Func<string,bool> launch) {
        string backup=Path.Combine(Path.GetDirectoryName(exe),"KeyPulse-previous-"+Current+".exe");
        if(File.Exists(backup)) backup=exe+"."+Guid.NewGuid().ToString("N")+".bak";
        bool moved=false,installed=false;
        try {
            File.Move(exe,backup);moved=true;
            File.Move(staged,exe);installed=true;
            if(!launch(exe)) throw new IOException("新版未能正常启动。");
            return null;
        } catch(Exception e) {
            try {
                if(installed) File.Move(exe,staged);
                if(moved) File.Move(backup,exe);
            } catch(Exception restore) {
                throw new IOException("无法自动恢复。请从此位置找回上一版程序：\n"+backup+"\n"+restore.Message,restore);
            }
            return e.Message;
        } finally {Discard(staged);}
    }
    public static void Apply(string exe,string staged) {
        try {
            string problem=Swap(exe,staged,LaunchChecked);
            if(problem!=null) {
                Launch(exe,"");
                System.Windows.MessageBox.Show("更新未完成，已重新启动原版本。\n"+problem,"KeyPulse");
            }
        } catch(Exception ex) {System.Windows.MessageBox.Show(ex.Message,"KeyPulse · 更新恢复");}
    }
}
}
