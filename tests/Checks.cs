using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
class Checks {
    static int CheckVendors(AppInfo[] apps){
        Check(Packages.RegisteredId("NvApp","NVIDIA App 11.0.9.603","NVIDIA Corporation","11.0.9.603")=="Nvidia.NvidiaApp","NVIDIA detection");
        Check(Packages.RegisteredId("NvApp.NvCPL","NVIDIA App driver settings","NVIDIA Corporation","1.0")==null,"driver helper");
        Check(Packages.RegisteredId("NvApp","NVIDIA App","Unrelated Publisher","1")==null,"publisher mismatch");
        var local=Packages.RegisteredApps();
        Console.WriteLine("NVIDIA App detected: "+local.ContainsKey("Nvidia.NvidiaApp"));
        Check(Packages.Links("https://www.nvidia.com/ru-ru/software/nvidia-app/").Single().id=="Nvidia.NvidiaApp","official page");
        foreach(var id in new[]{"RazerInc.RazerInstaller.Synapse4","SteelSeries.GG","Wagnardsoft.DisplayDriverUninstaller","Elgato.StreamDeck"}){
            var pack=Packages.Resolve(new AppInfo{id=id},"",false);
            Check(!pack.external && pack.hash.Length==64 && !pack.viaWinget,"vendor package "+id);
            Console.WriteLine("OK "+id+" "+new Uri(pack.url).Host);
        }
        Reject(()=>Packages.Links("https://www.nvidia.com.example.org/en-us/software/nvidia-app/"),"lookalike");
        foreach(var app in apps.Where(a=>a.standalone)){
            Check(Packages.Versions(app.id).Single()==app.version,"pinned version");
            if(app.bytes==0){Reject(()=>Packages.Resolve(app,"",false),"unsupported platform");continue;}
            var p=Packages.Resolve(app,"",false);
            Check(Packages.Links(p.url).Single().hash==p.hash && p.hash.Length==64 && !p.external,"direct link");
            Reject(()=>Packages.Resolve(app,"0.1",false),"unknown version");
            var invalid=Packages.Resolve(app,"",false);
            invalid.url+=".fake";
            Reject(()=>Packages.ValidateSource(invalid),"modified URL");
            invalid.url=p.url;invalid.hash=new string('a',64);
            Reject(()=>Packages.ValidateSource(invalid),"modified hash");
            string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".test");
            try{
                Packages.Fetch(p,path,(n,total)=>{},CancellationToken.None).GetAwaiter().GetResult();
                Check(new FileInfo(path).Length==p.bytes,"size");
                Console.WriteLine("PASS official download + SHA-256 "+p.id+" "+p.version+" "+p.bytes);
            }finally{File.Delete(path);}
        }
        return 0;
    }
    static int CheckOfficeAndBrowser(){
        var reg=Packages.RegisteredApps();
        Console.WriteLine("Local registry: Firefox {0}, Office {1}",reg.ContainsKey("Mozilla.Firefox"),reg.ContainsKey(Packages.Office));
        Check(Packages.RegisteredId("Mozilla Firefox","Mozilla Firefox (x64 ru)","Mozilla","162.0.2")=="Mozilla.Firefox.ru","localized Firefox");
        Check(Packages.RegisteredId("Firefox","Mozilla Firefox ESR (x86 ru)","Mozilla","141.2esr")=="Mozilla.Firefox.ESR.ru","ESR channel");
        Check(Packages.RegisteredId("Firefox","Firefox Developer Edition (x64 en-US)","Mozilla","141.2")=="Mozilla.Firefox.DeveloperEdition","developer channel");
        Check(Packages.RegisteredId("Firefox","Mozilla Maintenance Service","Mozilla","1")==null,"Mozilla helper");
        Check(Packages.RegisteredId("O365ProPlusRetail - ru-ru","Приложения Microsoft 365 для предприятий - ru-ru","Microsoft Corporation","16.0")==Packages.Office,"Russian Microsoft 365");
        Check(Packages.RegisteredId("HomeBusiness2024Retail - en-us","Office","Microsoft Corporation","16.0")==Packages.Office,"Office 2024");
        Check(Packages.RegisteredId("VisioProRetail - ru-ru","Microsoft Visio","Microsoft Corporation","16.0")==null,"standalone Visio");
        Check(Packages.RegisteredId("Microsoft.OfficeHub","Microsoft 365 Copilot","Microsoft Corporation","19.1")==null,"Office hub");
        var found=Packages.ReadInstalled(@"{""Sources"":[{""Packages"":[{""PackageIdentifier"":""Mozilla.Firefox.ru"",""Version"":""162""}]}]}");
        Check(found["Mozilla.Firefox"]=="162" && found.Count==2,"localized main card");
        Check(!Packages.Official(new AppInfo{id=Packages.Office},new Uri(Packages.OfficeSetup+".fake")),"Office exact source");
        var p=Packages.Resolve(Launcher.Catalog().Single(a=>a.id==Packages.Office),"",false);
        Check(p.url==Packages.OfficeSetup&&p.format=="exe"&&!p.external&&p.hash.Length==64,"Microsoft CDN");
        var xml=new System.Xml.XmlDocument();
        xml.LoadXml(Packages.OfficeConfig);
        Check(xml.SelectSingleNode("/Configuration/Add/Product[@ID='O365ProPlusRetail']/Language[@ID='MatchOS']")!=null &&
            xml.SelectSingleNode("//RemoveMSI|//Remove")==null && xml.SelectSingleNode("//Display[@Level='Full']")!=null,"Office config");
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".test");
        try {
            Packages.Fetch(p,path,(n,total)=>{},CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine("PASS Office CDN and SHA-256, bytes: "+new FileInfo(path).Length);
        } finally {File.Delete(path);}
        return 0;
    }
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static void Reject(Action action,string msg){
        try {action();}catch(Exception){return;}
        throw new Exception(msg);
    }
    static int Main(string[] args) {
        try {
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12; var apps=Launcher.Catalog();
            var q=apps.Single(a=>a.id==Packages.Qbt);
            Check(apps.Length==36 && apps.All(a=>Packages.ValidId(a.id)&&a.sources.Length>0),"catalog");
            if(args.Contains("unit")){
                Check(!Packages.ValidId("--id")&&!Packages.ValidId("abcd.efg --override")&&!Packages.ValidId("x.y\n"),"ID validation");
                Check(!Packages.Official(q,new Uri("https://sourceforge.net.example.org/projects/qbittorrent/")),"lookalike domain");
                Check(!Packages.Official(q,new Uri("https://sourceforge.net/projects/other/")),"wrong project");
                Check(!Packages.Official(q,new Uri("http://sourceforge.net/projects/qbittorrent/")),"insecure protocol");
                Reject(()=>Packages.ValidateSource(new Package {id="Yandex.Browser",url="https://download.cdn.yandex.net/browser/test.exe"}),"missing checksum");
                Reject(()=>Packages.ValidateSource(new Package {id="Oracle.JavaRuntimeEnvironment",url="https://example.org/setup.exe",external=true,manual=true}),"untrusted direct link");
                Check(Packages.GitHubFile(new Uri("https://github.com/example/demo/releases/download/v1/test.exe")),"GitHub release route");
                Check(!Packages.GitHubFile(new Uri("https://github.com/redirect?url=https://example.org/setup.exe")),"GitHub redirect");
                Check(Launcher.Sanitize(new Preferences{favorites=new[]{q.id,q.id}}).favorites.Length==1,"dedup");
                var found=Packages.ReadInstalled(@"{""Sources"":[{""Packages"":[{""PackageIdentifier"":""Mozilla.Firefox.ru"",""Version"":""162""}]}]}");
                Check(found["Mozilla.Firefox"]=="162" && found.Count==2,"installed package parsing");
                Console.WriteLine("PASS deterministic catalog, source, and preference checks");
                return 0;
            }
            if(args.Contains("vendors"))return CheckVendors(apps);
            if(args.Contains("office"))return CheckOfficeAndBrowser();
            Check(!Packages.ValidId("--id")&&!Packages.ValidId("abcd.efg --override")&&!Packages.ValidId("x.y\n"),"ID");
            Check(!Packages.Official(q,new Uri("https://sourceforge.net.example.org/projects/qbittorrent/")),"domain");
            Check(!Packages.Official(q,new Uri("https://sourceforge.net/projects/other/")),"project");
            Check(!Packages.Official(q,new Uri("http://sourceforge.net/projects/qbittorrent/")),"protocol");
            Reject(()=>Packages.Links("https://example.org/setup.exe"),"arbitrary executable");
            Reject(()=>Packages.Links("https://browser.yandex.ru.example.org/"),"lookalike site");
            Reject(()=>Packages.Links("https://github.com.example.org/test/demo/releases/download/1/app.exe"),"GitHub lookalike");
            Reject(()=>Packages.ValidateSource(new Package {id="Yandex.Browser",url="https://download.cdn.yandex.net/browser/test.exe"}),"missing checksum");
            Reject(()=>Packages.ValidateSource(new Package {id="Oracle.JavaRuntimeEnvironment",url="https://example.org/setup.exe",external=true,manual=true}),"untrusted direct link");
            Check(Packages.GitHubFile(new Uri("https://github.com/example/demo/releases/download/v1/test.exe")),"GitHub release");
            Check(!Packages.GitHubFile(new Uri("https://github.com/redirect?url=https://example.org/setup.exe")),"redirect");
            foreach(var site in new[]{"https://browser.yandex.ru/","https://www.java.com/en/download/manual.jsp"}){
                var p=Packages.Links(site).Single();
                Check(!p.external && !p.manual && p.hash.Length==64 && p.format=="exe","publisher mapping");
                Console.WriteLine(p.id+" "+p.url);
            }
            Check(Launcher.Sanitize(new Preferences{favorites=new[]{q.id,q.id}}).favorites.Length==1,"dedup");
            Check(Packages.Search("qbitTorrent").Any(a=>a.id==q.id),"search");
            Console.WriteLine("Index "+Packages.Index().Length);
            Console.WriteLine("GitHub search "+Packages.Repos("7zip").Length); var github=Packages.Links("https://github.com/ip7z/7zip");
            Check(github.Any(x=>x.hash!=null && x.format=="msi" && !x.viaWinget),"github");
            Console.WriteLine("GitHub files "+github.Length);
            var page=Packages.Links("https://www.7-zip.org/download.html");
            Check(page.Length==1 && page[0].id=="7zip.7zip" && page[0].hash.Length==64,"publisher page");
            Console.WriteLine("Links on site "+page.Length);
            var versions=Packages.Versions(q.id);
            Console.WriteLine("Versions: "+versions.Length);
            var prior=Packages.Resolve(q,versions[1],false);
            Check(prior.version==versions[1],"versions");
            Package lt=null;
            try { lt=Packages.Resolve(q,"",true); }
            catch(System.Net.Http.HttpRequestException ex) {
                if(!ex.Message.Contains("403")&&!ex.Message.Contains("429"))throw;
                Console.WriteLine("SKIP qBittorrent lt12 confirmation: upstream returned HTTP 403/429");
            }
            if(lt!=null){
                Console.WriteLine("LT12: "+lt.url+" "+lt.bytes);
                Check(lt.url.Contains("lt12")&&lt.hash.Length==64,"variant");
            }
            var extra=Packages.Resolve(new AppInfo{id="Microsoft.PowerToys"},"",false);
            Check(!extra.viaWinget&&extra.external&&extra.url.StartsWith("https://github.com/"),"external package");
            Console.WriteLine("Extended WinGet "+extra.version+" "+extra.bytes);
            int bad=0;
            Parallel.ForEach(apps.Where(a=>args.Contains("all")||a.id==q.id||a.key=="7zip"),new ParallelOptions{MaxDegreeOfParallelism=4},app=>{
                try{
                    var p=Packages.Resolve(app,"",false);
                    Console.WriteLine(p.id+" "+p.version+" "+p.bytes+" "+p.format);
                    if(app.id==q.id||app.key=="7zip"){
                        string tmp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".test");
                        try {
                            Packages.Fetch(p,tmp,(n,total)=>{},CancellationToken.None).GetAwaiter().GetResult();
                            using(var stream=File.Open(tmp,FileMode.Open,FileAccess.Read,FileShare.Read)) Packages.MarkInternet(tmp,p.url); Check(new FileInfo(tmp).Length>100000,"empty file");
                            Console.WriteLine("Verified file "+app.id);
                        }finally { File.Delete(tmp); }
                    }
                } catch(Exception ex){Console.WriteLine("FAIL "+app.id+": "+ex);Interlocked.Increment(ref bad);}
            });
            return bad;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}



