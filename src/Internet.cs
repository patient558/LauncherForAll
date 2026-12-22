using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Web.Script.Serialization;

static partial class Packages {
    class PublisherFile {
        public string url {get;set;}
        public string hash {get;set;}
        public long bytes {get;set;}
    }
    class StandaloneApp {
        public string version {get;set;}
        public string page {get;set;}
        public PublisherFile x64 {get;set;}
        public PublisherFile arm64 {get;set;}
        public PublisherFile Current {get{return Architecture=="ARM64"?arm64:x64;}}
    }
    internal static string Architecture {
        get {return String.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE",EnvironmentVariableTarget.Machine),"ARM64",StringComparison.OrdinalIgnoreCase)?"ARM64":"x64";}
    }
    class PublisherRules {
        public Dictionary<string,StandaloneApp> standalone {get;set;}
        public Dictionary<string,string[]> sources {get;set;}
        public Dictionary<string,string[]> families {get;set;}
        public Dictionary<string,string> pages {get;set;}
    }
    static readonly PublisherRules Publishers=LoadPublishers();
    static PublisherRules LoadPublishers(){
        using(var reader=new StreamReader(typeof(Packages).Assembly.GetManifestResourceStream("sources.json"))){
            var rules=new JavaScriptSerializer().Deserialize<PublisherRules>(reader.ReadToEnd());
            foreach(var pair in rules.standalone){
                var entry=pair.Value;
                rules.pages[entry.page.Substring("https://".Length)]=pair.Key;
                rules.sources[pair.Key]=new[]{entry.x64,entry.arm64}.Where(f=>f!=null).Select(f=>f.url.Substring("https://".Length)).ToArray();
            }
            return rules;
        }
    }
    public static void ApplyPublisherVersions(AppInfo[] apps){
        foreach(var app in apps){
            StandaloneApp release;
            if(!Publishers.standalone.TryGetValue(app.id,out release))continue;
            app.standalone=true;
            app.version=release.version;
            app.bytes=release.Current==null?0:release.Current.bytes;
        }
    }
    public static string[] PublisherIds() { return Publishers.sources.Keys.ToArray(); }
    static string[] SourcesFor(string id){
        string[] sources;
        if(Publishers.sources.TryGetValue(id,out sources))return sources;
        return Publishers.families.Where(g=>id.StartsWith(g.Key,StringComparison.Ordinal))
            .SelectMany(g=>g.Value).ToArray();
    }
    public static bool GitHubFile(Uri uri){
        if(!WebLink(uri.AbsoluteUri))return false;
        if(uri.Host=="raw.githubusercontent.com")return Regex.IsMatch(uri.AbsolutePath,@"^/[\w.-]+/[\w.-]+/[^/]+/.+");
        return uri.Host=="github.com" && Regex.IsMatch(uri.AbsolutePath,@"^/[\w.-]+/[\w.-]+/(?:releases/(?:latest/)?download|raw)/.+");
    }
    static bool GitHubDestination(Uri uri){
        return WebLink(uri.AbsoluteUri) && (GitHubFile(uri)||uri.Host=="release-assets.githubusercontent.com"||
            uri.Host=="objects.githubusercontent.com"||uri.Host=="github-releases.githubusercontent.com");
    }
    public static void ValidateSource(Package p){
        if(!WebLink(p.url))throw new Exception("Недопустимый адрес установщика.");
        var uri=new Uri(p.url);
        StandaloneApp release;
        if(Publishers.standalone.TryGetValue(p.id,out release)){
            var file=release.Current;
            if(file==null || p.manual || p.external || p.url!=file.url || p.hash!=file.hash ||
               p.version!=release.version || p.format!="exe" || p.bytes!=file.bytes)
                throw new Exception("Файл не совпадает с проверенным выпуском издателя.");
            return;
        }
        if(p.id!=Office && p.external && GitHubFile(uri))return;
        if(p.manual || !Regex.IsMatch(p.hash??"",@"\A[0-9a-f]{64}\z") ||
           !Official(new AppInfo{id=p.id},uri))
            throw new Exception("LFA не смог подтвердить официальный источник и SHA-256. Установка заблокирована. Можно отдельно найти проект на GitHub.");
    }
    static Package[] PublisherLink(Uri uri){
        // A pasted page identifies a product only. The installer and hash are
        // always resolved together, never taken from an arbitrary HTML link.
        string path=uri.Host+uri.AbsolutePath;
        bool file=Regex.IsMatch(uri.AbsolutePath,@"(?i)\.(?:msi|exe)(?:/download)?$");
        var ids=Publishers.sources.Where(pair=>pair.Value.Any(s=>path.StartsWith(s,StringComparison.Ordinal)))
            .OrderByDescending(pair=>pair.Value.Where(s=>path.StartsWith(s,StringComparison.Ordinal)).Max(s=>s.Length))
            .Select(pair=>pair.Key).ToList();
        if(!file){
            var page=Publishers.pages.Where(x=>path==x.Key.TrimEnd('/') ||
                path.StartsWith(x.Key.TrimEnd('/')+"/",StringComparison.Ordinal)).OrderByDescending(x=>x.Key.Length).FirstOrDefault();
            if(page.Value!=null)return new[]{Resolve(new AppInfo{id=page.Value},"",false)};
        }
        foreach(var id in ids.Take(5)){
            var pack=Resolve(new AppInfo{id=id},"",false);
            if(new Uri(pack.url).AbsoluteUri==uri.AbsoluteUri)return new[]{pack};
        }
        throw new Exception("Адрес не совпадает с проверенным источником. Найдите приложение в каталоге или укажите официальный репозиторий GitHub.");
    }
    public static object[] Index() {
        var rows=Winget("search --query \"\"").Split('\n').SkipWhile(s=>!Regex.IsMatch(s,@"^-{8,}$")).Skip(1);
        var results=new List<object>();
        var pattern=new Regex(@"^(.+)\s+(\S+\.\S+)\s+(\S+)\s*$");
        foreach(var row in rows) {
            var fields=pattern.Match(row);
            if(!fields.Success || !ValidId(fields.Groups[2].Value)) continue;
            results.Add(new[]{fields.Groups[2].Value,fields.Groups[1].Value.Trim(),fields.Groups[3].Value});
        }
        if(results.Count==0) throw new Exception("Не удалось прочитать список WinGet.");
        return results.ToArray();
    }
    public static bool WebLink(string s){
        Uri u;
        return s!=null && s.Length<=2048 && Uri.TryCreate(s,UriKind.Absolute,out u) &&
            u.Scheme=="https" && u.IsDefaultPort && u.UserInfo=="" && u.HostNameType==UriHostNameType.Dns &&
            !u.IsLoopback && u.Host.Contains(".") && !s.Any(Char.IsControl);
    }
    static string ReadPage(Uri uri,out Uri final) {
        using(var request=new HttpRequestMessage(HttpMethod.Get,uri)){
            request.Headers.UserAgent.ParseAdd("LauncherForAll/1.0");
            using(var res=Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()) {
                final=res.RequestMessage.RequestUri;
                if(!WebLink(final.AbsoluteUri)) throw new Exception("Перенаправление за пределы HTTPS.");
                if((int)res.StatusCode==403 || (int)res.StatusCode==429)
                    throw new Exception("Сервер ограничил число запросов. Укажите прямой адрес EXE/MSI или повторите позже.");
                res.EnsureSuccessStatusCode();
                res.Content.LoadIntoBufferAsync(4194304).GetAwaiter().GetResult();
                return res.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            }
        }
    }
    class RepoResults { public Repository[] items {get;set;} }
    class Repository {
        public string full_name {get;set;}
        public int stargazers_count {get;set;}
    }
    public static object[] Repos(string query) {
        if(String.IsNullOrWhiteSpace(query)||query.Length>100) throw new Exception("Введите название программы до 100 символов.");
        var uri=new Uri("https://api.github.com/search/repositories?per_page=12&q="+Uri.EscapeDataString(query+" in:name fork:false"));
        Uri final;
        var json=new JavaScriptSerializer();
        var results=json.Deserialize<RepoResults>(ReadPage(uri,out final));
        return results.items.Where(x=>Regex.IsMatch(x.full_name,@"^[\w.-]+/[\w.-]+$"))
            .Select(x=>(object)new {name=x.full_name,stars=x.stargazers_count}).ToArray();
    }
    class Release {
        public string tag_name {get;set;}
        public bool prerelease {get;set;}
        public ReleaseFile[] assets {get;set;}
    }
    class ReleaseFile {
        public string browser_download_url {get;set;}
        public string digest {get;set;}
        public long size {get;set;}
    }
    static Release[] PublishedRelease(string slug,string tag) {
        Uri final;
        var root="https://github.com/"+slug+"/releases/";
        if(tag=="") {
            ReadPage(new Uri(root+"latest"),out final);
            if(!final.AbsoluteUri.StartsWith(root+"tag/",StringComparison.OrdinalIgnoreCase))
                throw new Exception("У проекта нет опубликованного стабильного релиза. Укажите адрес конкретного релиза.");
            tag=final.AbsoluteUri.Substring((root+"tag/").Length);
        }
        var html=ReadPage(new Uri(root+"expanded_assets/"+tag),out final);
        var assets=new List<ReleaseFile>();
        foreach(string row in Regex.Split(html,@"</li>")) {
            var href=Regex.Match(row,@"href=""(/[^""]+/releases/download/[^""]+)""");
            if(!href.Success) continue;
            var link=new Uri(final,WebUtility.HtmlDecode(href.Groups[1].Value));
            if(!link.AbsoluteUri.StartsWith(root+"download/",StringComparison.OrdinalIgnoreCase)) continue;
            assets.Add(new ReleaseFile{browser_download_url=link.AbsoluteUri,
                digest=Regex.Match(row,@"sha256:[0-9a-f]{64}").Value});
        }
        return new[]{new Release{tag_name=tag,assets=assets.ToArray()}};
    }
    static Package MakeLink(string id,Uri uri,string version,long bytes,string digest){
        var file=Path.GetFileName(Regex.Replace(uri.AbsolutePath,@"(?i)(\.(?:exe|msi))/download$","$1"));
        var format=Path.GetExtension(file).TrimStart('.').ToLowerInvariant();
        if((format!="msi"&&format!="exe") || !GitHubFile(uri)) return null;
        return new Package {id=id,manual=true,external=true,version=version,url=uri.AbsoluteUri,
            hash=Regex.IsMatch(digest??"",@"^sha256:[0-9a-fA-F]{64}$")?digest.Substring(7).ToLowerInvariant():null,
            format=format,bytes=bytes,token=Guid.NewGuid().ToString("N")};
    }
    public static Package[] Links(string address) {
        if(!WebLink(address)) throw new Exception("Вставьте полную HTTPS-ссылку на репозиторий GitHub, страницу загрузок, EXE или MSI.");
        var uri=new Uri(address);
        if(uri.Host!="github.com" && uri.Host!="raw.githubusercontent.com")return PublisherLink(uri);
        var direct=MakeLink(address,uri,"По ссылке",0,null);
        if(direct!=null) {
            direct.bytes=Size(uri);
            return new[]{direct};
        }
        var result=new List<Package>();
        Uri final;
        var repo=Regex.Match(uri.AbsolutePath,@"^/([\w.-]+)/([\w.-]+)(?:/releases(?:/latest|/tag/([^/]+))?)?/?$");
        if(uri.Host=="github.com" && repo.Success) {
            var slug=repo.Groups[1].Value+"/"+repo.Groups[2].Value;
            var tag=repo.Groups[3].Value;
            string endpoint="https://api.github.com/repos/"+slug+"/releases";
            Release[] releases;
            try {
                var data=ReadPage(new Uri(endpoint+(tag!=""?"/tags/"+tag:uri.AbsolutePath.EndsWith("/latest")?"/latest":"?per_page=10")),out final);
                var json=new JavaScriptSerializer{MaxJsonLength=4194304};
                releases=json.Deserialize<Release[]>(data.TrimStart().StartsWith("[")?data:"["+data+"]");
            } catch(Exception) { releases=PublishedRelease(slug,tag); }
            foreach(var r in releases.OrderBy(x=>x.prerelease)) {
                foreach(var asset in r.assets) {
                    var p=MakeLink(address,new Uri(asset.browser_download_url),r.tag_name+(r.prerelease?" · предварительная":""),asset.size,asset.digest);
                    if(p!=null) result.Add(p);
                }
            }
        } else throw new Exception("Укажите репозиторий GitHub, страницу релиза или прямую ссылку на EXE/MSI в репозитории.");
        if(result.Count==0) throw new Exception("На странице нет прямых ссылок на EXE или MSI. Попробуйте другую страницу релизов или вставьте адрес файла.");
        return result.Take(200).ToArray();
    }
}

