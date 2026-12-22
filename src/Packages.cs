using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;

public class AppInfo {
    public string id, name, key, cat, tags, version;
    public bool open,standalone;
    public string[] sources;
    public long bytes;
}
public class Package {
    public string id, version, url, hash, format, token;
    public long bytes;
    public bool external, manual, lt12;
    public bool viaWinget { get { return format!="exe" && format!="msi"; } }
}

static partial class Packages {
    static readonly HttpClient Http = new HttpClient(new HttpClientHandler { MaxAutomaticRedirections=10 }) {
        Timeout=TimeSpan.FromSeconds(55)
    };
    public static readonly string WingetPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps","winget.exe");
    public const string Qbt="qBittorrent.qBittorrent";
    public const string Office="Microsoft.Office";
    public const string OfficeSetup="https://officecdn.microsoft.com/pr/wsus/setup.exe";
    // ODT setup.exe needs a configuration. Keep the existing Office architecture,
    // show the installer and never request removal of prior MSI products.
    internal const string OfficeConfig=
        "<Configuration><Add><Product ID=\"O365ProPlusRetail\">"+
        "<Language ID=\"MatchOS\" Fallback=\"en-us\"/></Product></Add>"+
        "<Display Level=\"Full\" AcceptEULA=\"FALSE\"/></Configuration>";
    const string Options=" -s winget --disable-interactivity";
    public static bool ValidId(string s) { return s!=null && Regex.IsMatch(s,@"\A[\p{L}\p{N}][\p{L}\p{N}_+&!.-]{0,150}\.[\p{L}\p{N}_+&!-]+\z") && s.Length<=180; }
    static bool ValidVersion(string s) { return s!=null && Regex.IsMatch(s,@"\A[0-9A-Za-z][A-Za-z0-9_.+~-]{0,95}\z"); }

    static string Winget(string args, bool installing=false, int timeout=45000, CancellationToken cancel=default(CancellationToken)) {
        cancel.ThrowIfCancellationRequested();
        var info=new ProcessStartInfo(WingetPath,args+Options) {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true,
            RedirectStandardError=true, StandardOutputEncoding=Encoding.UTF8, StandardErrorEncoding=Encoding.UTF8
        };
        using(var proc=new Process {StartInfo=info}) {
            try { proc.Start(); }
            catch(Exception) { throw new Exception("Не удалось запустить WinGet. Проверьте «Установщик приложений» Microsoft и псевдоним winget.exe."); }
            var output=proc.StandardOutput.ReadToEndAsync();
            var errors=proc.StandardError.ReadToEndAsync();
            using(cancel.Register(()=>{try{proc.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}})){
                if(!proc.WaitForExit(installing?-1:timeout)){
                    try {proc.Kill();} catch {}
                    throw new Exception("WinGet не ответил за "+(timeout/1000)+" секунд. Проверьте интернет и повторите попытку.");
                }
            }
            cancel.ThrowIfCancellationRequested();
            Task.WaitAll(output,errors);
            if(proc.ExitCode!=0) {
                if(args.StartsWith("search ") && (uint)proc.ExitCode==0x8A150014) return "";
                throw new Exception((installing?"Установка не завершена. ":"Версия или источник недоступны. ")+"Код WinGet 0x"+proc.ExitCode.ToString("X8"));
            }
            return Regex.Replace(output.Result,@"\x1B\[[0-9;?]*[a-zA-Z]","").Replace("\r","");
        }
    }

    public static AppInfo[] Search(string q) {
        if(string.IsNullOrWhiteSpace(q)||!Regex.IsMatch(q,@"\A[\p{L}\p{N}][\p{L}\p{N}_ +.#-]{0,79}\z"))
            throw new Exception("Для поиска WinGet введите название приложения без специальных символов.");
        var lines=Winget("search --query \""+q+"\" --count 40").Split('\n');
        var result=new List<AppInfo>();
        // Fixed-width WinGet table. Never treat a shortened ID as a package.
        int line=Array.FindIndex(lines,x=>Regex.IsMatch(x,@"^-{8,}$"));
        if(line<=0) return result.ToArray();
        var columns=Regex.Matches(lines[line-1],@"\S+");
        if(columns.Count<3) return result.ToArray();
        int col=columns[1].Index;
        foreach(string row in lines.Skip(line+1)) {
            if(row.Length<=col) continue;
            var parts=Regex.Split(row.Substring(col).Trim(),@"\s+");
            if(parts.Length<2||!ValidId(parts[0])||!Char.IsWhiteSpace(row[col-1])) continue;
            result.Add(new AppInfo{id=parts[0],name=row.Substring(0,col).Trim(),version=parts[1],cat="WinGet"});
        }
        return result.ToArray();
    }
    public static string[] Versions(string id) {
        if(!ValidId(id)) throw new Exception("Некорректный ID");
        if(Publishers.standalone.ContainsKey(id))return new[]{Publishers.standalone[id].version};
        return Winget("show --id "+id+" -e --versions").Split('\n').SkipWhile(s=>!Regex.IsMatch(s,@"^-{3,}$"))
            .Skip(1).Select(s=>s.Trim()).Where(ValidVersion).Distinct().ToArray();
    }
    // Returned values are hints for icons only. Never use these URLs to install.
    public static string IconHint(string id,CancellationToken cancel) {
        if(!ValidId(id))return null;
        var metadata=Winget("show --id "+id+" -e",false,5000,cancel);
        var site=Regex.Match(metadata,@"(?im)^(?:Homepage|Домашняя страница|Package Url|Сайт пакета): *(https?://\S+)");
        Uri page;
        if(site.Success && Uri.TryCreate(site.Groups[1].Value,UriKind.Absolute,out page) &&
            page.HostNameType==UriHostNameType.Dns && page.Host.Contains(".") &&
            !Regex.IsMatch(page.Host,@"(^|\.)(github\.com|sourceforge\.net|github\.io|gitlab\.com|microsoft\.com|google\.com)$"))
            return page.IdnHost;
        return null;
    }
    public static bool Official(AppInfo app, Uri url) {
        StandaloneApp release;
        if(Publishers.standalone.TryGetValue(app.id,out release))
            return release.Current!=null && url.AbsoluteUri==release.Current.url;
        if(app.id==Office)return url.AbsoluteUri==OfficeSetup;
        return ValidId(app.id) && url.Scheme=="https" && url.IsDefaultPort && url.UserInfo=="" &&
            SourcesFor(app.id).Any(s=>url.GetLeftPart(UriPartial.Path).StartsWith("https://"+s,StringComparison.Ordinal));
    }
    public static Package Resolve(AppInfo app, string version, bool lt12) {
        StandaloneApp release;
        if(Publishers.standalone.TryGetValue(app.id,out release)){
            if(lt12||(!String.IsNullOrEmpty(version)&&version!=release.version))
                throw new Exception("Для этого приложения доступен только проверенный выпуск "+release.version);
            var file=release.Current;
            if(file==null)throw new Exception("Нет проверенного установщика для "+Architecture+".");
            var result=new Package{id=app.id,version=release.version,format="exe",url=file.url,
                hash=file.hash,bytes=file.bytes,token=Guid.NewGuid().ToString("N")};
            ValidateSource(result);
            return result;
        }
        if(app.id==Office && !String.IsNullOrEmpty(version))
            throw new Exception("Для Microsoft 365 доступен текущий загрузчик Microsoft. Другие редакции выберите на сайте Microsoft.");
        if(!ValidId(app.id) || (!String.IsNullOrEmpty(version)&&!ValidVersion(version))) throw new Exception("Некорректный ID или версия");
        var data=Winget("show --id "+app.id+" -e"+(String.IsNullOrEmpty(version)?"":" --version "+version));
        var matches=Regex.Matches(data,@"(?m)^\s*[^:\n]+:\s*(https://\S+) *\n +[^:\n]*SHA-?256[^:\n]*:\s*([a-fA-F0-9]{64}) *$");
        if(matches.Count!=1) throw new Exception("WinGet не нашёл однозначный HTTPS-установщик с SHA-256. Попробуйте другую версию.");
        var match=matches[0];
        var ver=Regex.Match(data,@"(?m)\["+Regex.Escape(app.id)+@"\]\s*\n[^:\n]+: *([^\n]+)").Groups[1].Value.Trim();
        if(!ValidVersion(ver)||(!String.IsNullOrEmpty(version)&&version!=ver)) throw new Exception("Не удалось подтвердить номер версии.");
        var p=new Package{id=app.id,version=ver,url=match.Groups[1].Value,hash=match.Groups[2].Value.ToLowerInvariant(),
            token=Guid.NewGuid().ToString("N"),lt12=lt12};
        if(lt12) {
            if(p.id!=Qbt || !p.url.EndsWith("_x64_setup.exe/download") || !String.IsNullOrEmpty(version))
                throw new Exception("Сборка lt12 доступна только для актуального выпуска x64.");
            var html=Http.GetStringAsync("https://www.qbittorrent.org/download").GetAwaiter().GetResult();
            var alt=p.url.Replace("_x64_setup.exe/download","_lt12_x64_setup.exe/download");
            var checksum=Regex.Match(html,@"(?i)<td[^>]*>\s*"+Regex.Escape(ver)+@"\s*\(lt12\)\s*</td>\s*<td[^>]*>\s*(?:<[^>]+>\s*)*([0-9a-f]{64})");
            if(!html.Contains(alt)||!checksum.Success||!html.ToLowerInvariant().Contains(p.hash))
                throw new Exception("Сайт qBittorrent не подтвердил версию и контрольную сумму lt12.");
            p.url=alt;
            p.hash=checksum.Groups[1].Value.ToLowerInvariant();
        }
        var uri=new Uri(p.url);
        p.external=GitHubFile(uri);
        ValidateSource(p);
        p.format=Path.GetExtension(uri.AbsolutePath.Replace(".exe/download",".exe")).TrimStart('.').ToLowerInvariant();
        if(!Regex.IsMatch(p.format,@"^[a-z0-9]{1,8}$")) p.format="winget";
        if(Regex.IsMatch(p.format,@"^(zip|7z|rar)$")||Regex.IsMatch(data,@"(?im)^ +[^:\n]+: (?:portable|zip) *$"))
            throw new Exception("Поддерживаются только обычные установщики Windows. Архивы и переносимые версии исключены.");
        if(p.format=="winget"){
            var kind=Regex.Match(data,@"(?im)^ +[^:\n]+: (exe|burn|inno|nullsoft|wix|msi) *$").Groups[1].Value.ToLowerInvariant();
            if(kind!="")p.format=(kind=="wix"||kind=="msi")?"msi":"exe";
        }
        p.bytes=Size(uri);
        return p;
    }
    public static long Size(Uri uri) {
        try {
            using(var limit=new CancellationTokenSource(10000))
            using(var request=new HttpRequestMessage(HttpMethod.Head,uri))
            using(var res=Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,limit.Token).GetAwaiter().GetResult()){
                long n=res.Content.Headers.ContentLength??0;
                if(res.IsSuccessStatusCode && n>10000 && !IsHtml(res)) return n;
            }
        } catch(Exception) {}
        return 0;
    }
    static bool IsHtml(HttpResponseMessage r) {
        return r.Content.Headers.ContentType!=null && r.Content.Headers.ContentType.MediaType.Contains("html");
    }
    static HttpRequestMessage DownloadRequest(Package p) {
        var request=new HttpRequestMessage(HttpMethod.Get,p.url);
        StandaloneApp release;
        if(Publishers.standalone.TryGetValue(p.id,out release))request.Headers.Referrer=new Uri(release.page);
        return request;
    }
    public static async Task Fetch(Package p,string file,Action<long,long> report,CancellationToken cancel) {
        ValidateSource(p);
        using(var request=DownloadRequest(p))
        using(var res=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel)) {
            res.EnsureSuccessStatusCode();
            if(Publishers.standalone.ContainsKey(p.id) && res.RequestMessage.RequestUri.AbsoluteUri!=p.url)
                throw new Exception("Издатель изменил адрес файла. Загрузка остановлена.");
            if(p.external && !GitHubDestination(res.RequestMessage.RequestUri)) throw new Exception("Загрузка перенаправлена за пределы GitHub.");
            if(IsHtml(res) || res.RequestMessage.RequestUri.Scheme!="https") throw new Exception("Сервер не вернул установщик по HTTPS.");
            var length=res.Content.Headers.ContentLength??0;
            using(var input=await res.Content.ReadAsStreamAsync())
            using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true))
            using(var hash=SHA256.Create())
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel)) {
                var timer=Stopwatch.StartNew();
                byte[] buf=new byte[131072]; long n=0; int read;
                using(cancel.Register(()=>input.Dispose()))
                using(timeout.Token.Register(()=>input.Dispose())) {
                    do {
                        timeout.CancelAfter(45000);
                        read=await input.ReadAsync(buf,0,buf.Length,timeout.Token);
                        if(read==0) break;
                        await output.WriteAsync(buf,0,read,cancel);
                        hash.TransformBlock(buf,0,read,null,0);
                        n+=read;
                        if(timer.ElapsedMilliseconds>=130){ report(n,length); timer.Restart(); }
                    } while(true);
                }
                report(n,length>0?length:n);
                hash.TransformFinalBlock(new byte[0],0,0);
                string actual=BitConverter.ToString(hash.Hash).Replace("-","").ToLowerInvariant();
                if(p.manual && p.hash==null) {
                    if(System.Windows.Forms.MessageBox.Show("Источник не указал SHA-256. Сверьте адрес и сумму с сайтом издателя перед запуском.\n\n"+p.url+"\n\nSHA-256\n"+actual+"\n\nЗапустить скачанный файл?", "LauncherForAll",System.Windows.Forms.MessageBoxButtons.YesNo,System.Windows.Forms.MessageBoxIcon.Warning,System.Windows.Forms.MessageBoxDefaultButton.Button2)!=System.Windows.Forms.DialogResult.Yes)
                        throw new Exception("Запуск отменён");
                    p.hash=actual;
                }
                if(actual!=p.hash)
                    throw new Exception("SHA-256 не совпадает. Запуск заблокирован. Проверьте наличие свежей версии.");
            }
        }
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string path,uint access,uint share,
        IntPtr security,uint disposition,uint flags,IntPtr template);
    public static void MarkInternet(string file,string url) {
        if(new DriveInfo(Path.GetPathRoot(file)).DriveFormat!="NTFS") return;
        using(var handle=CreateFile(file+":Zone.Identifier",0x40000000,1,IntPtr.Zero,2,0,IntPtr.Zero)) {
            if(handle.IsInvalid) throw new System.ComponentModel.Win32Exception();
            using(var output=new FileStream(handle,FileAccess.Write))
            using(var writer=new StreamWriter(output,Encoding.ASCII))
                writer.Write("[ZoneTransfer]\r\nZoneId=3\r\nHostUrl="+url+"\r\n");
        }
    }
    public static string Install(Package p,string dir,Action<string,long,long> report,CancellationToken cancel) {
        cancel.ThrowIfCancellationRequested();
        ValidateSource(p);
        if(p.viaWinget) {
            report("winget",0,p.bytes);
            Winget("install --id "+p.id+" -e --version "+p.version+" --interactive",true);
            return "WinGet завершил установку";
        }
        if(p.id==Office)dir=Directory.CreateDirectory(Path.Combine(dir,p.token)).FullName;
        string file=Path.Combine(dir,p.id==Office?"setup.exe":p.token+"."+p.format);
        string config=p.id==Office?Path.Combine(dir,p.token+".xml"):null;
        try {
            report("download",0,p.bytes);
            Fetch(p,file,(n,total)=>report("download",n,total),cancel).GetAwaiter().GetResult();
            cancel.ThrowIfCancellationRequested();
            using(var lockFile=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                using(var sha=SHA256.Create())
                    if(BitConverter.ToString(sha.ComputeHash(lockFile)).Replace("-","").ToLowerInvariant()!=p.hash)
                        throw new Exception("Файл изменился. Запуск заблокирован.");
                // Mark the file as downloaded from the Internet for the Windows shell.
                MarkInternet(file,p.url);
                cancel.ThrowIfCancellationRequested();
                report("setup",p.bytes,p.bytes);
                var start=new ProcessStartInfo(file){UseShellExecute=true,WorkingDirectory=dir};
                if(config!=null){
                    File.WriteAllText(config,OfficeConfig,new UTF8Encoding(false));
                    start.Arguments="/configure \""+config+"\"";
                }
                using(var configLock=config==null?null:File.Open(config,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    if(configLock!=null && File.ReadAllText(config)!=OfficeConfig)
                        throw new Exception("Параметры установки Office изменились. Запуск заблокирован.");
                    using(var child=Process.Start(start)){
                        if(child==null) return "Установщик передан Windows";
                        child.WaitForExit();
                        if(child.ExitCode==3010) return "Требуется перезагрузка";
                        if(child.ExitCode!=0) throw new Exception("Установщик завершился с кодом "+child.ExitCode);
                        return "Установщик завершил работу";
                    }
                }
            }
        } finally {
            try {File.Delete(file);} catch(IOException){}
            if(config!=null)try {File.Delete(config);Directory.Delete(dir);} catch(IOException){}
        }
    }
}

