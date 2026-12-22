using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

static partial class Packages {
    sealed class ExportFile { public Source[] Sources {get;set;} }
    sealed class Source { public Entry[] Packages {get;set;} }
    sealed class Entry {
        public string PackageIdentifier {get;set;}
        public string Version {get;set;}
    }

    // Only use exact package IDs. The human-readable "list" table can truncate IDs.
    public static Dictionary<string,string> ReadInstalled(string json) {
        var document=new JavaScriptSerializer {MaxJsonLength=16000000}.Deserialize<ExportFile>(json);
        if(document==null || document.Sources==null) throw new InvalidDataException();
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var source in document.Sources)
            foreach(var entry in source.Packages??new Entry[0])
                if(ValidId(entry.PackageIdentifier))
                    AddProduct(result,entry.PackageIdentifier,entry.Version);
        return result;
    }

    // Stable uninstall names for common apps that can also be installed outside WinGet.
    static readonly Dictionary<string,string> KnownNames=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
        {"Google Chrome","Google.Chrome"},{"Telegram Desktop","Telegram.TelegramDesktop"},
        {"7-Zip","7zip.7zip"},{"qBittorrent","qBittorrent.qBittorrent"},{"VLC media player","VideoLAN.VLC"},
        {"Microsoft Visual Studio Code","Microsoft.VisualStudioCode"},{"Microsoft Visual Studio Code (User)","Microsoft.VisualStudioCode"},
        {"Steam","Valve.Steam"},{"Discord","Discord.Discord"},{"Spotify","Spotify.Spotify"},
        {"OBS Studio","OBSProject.OBSStudio"},{"Brave","Brave.Brave"},{"Git","Git.Git"},
        {"Yandex","Yandex.Browser"},{"Яндекс Браузер","Yandex.Browser"},{"Yandex Browser","Yandex.Browser"},
        {"WinRAR","RARLab.WinRAR"},{"Notepad++","Notepad++.Notepad++"},{"Bitwarden","Bitwarden.Bitwarden"}
    };
    // Localized Firefox packages share their main card, but ESR and Developer
    // Edition stay separate. Never strip arbitrary suffixes from other IDs.
    static readonly Regex LocalFirefox=new Regex(
        @"^(Mozilla\.Firefox(?:\.ESR|\.DeveloperEdition)?)\.[a-z]{2,3}(?:-[a-z0-9]{2,8})*$",RegexOptions.IgnoreCase);
    static void AddProduct(Dictionary<string,string> result,string id,string version) {
        if(!result.ContainsKey(id)||String.IsNullOrEmpty(result[id]))result[id]=version??"";
        var localized=LocalFirefox.Match(id);
        if(localized.Success&&!id.Equals("Mozilla.Firefox.ESR",StringComparison.OrdinalIgnoreCase)){
            var group=localized.Groups[1].Value;
            if(!result.ContainsKey(group))result[group]=version??"";
        }
    }

    static readonly Regex OfficeSuite=new Regex(
        @"^(?:O365(?:ProPlus|Business|HomePrem|EduCloud|SmallBusPrem)|(?:ProPlus|Professional|HomeBusiness|HomeStudent|Home|Standard|Personal)(?:2019|2021|2024)?)(?:Retail|Volume)(?:\s*-\s*[a-z]{2,3}-[a-z0-9]{2,8})?$",RegexOptions.IgnoreCase);
    static readonly Regex FirefoxName=new Regex(
        @"^(?:Mozilla )?Firefox(?: (ESR|Developer Edition))?(?: \d+(?:\.\d+)*(?:esr)?)?(?: \((?:x64|x86|arm64)(?: ([a-z]{2,3}(?:-[a-z0-9]{2,8})*))?\))?$",RegexOptions.IgnoreCase);

    internal static string RegisteredId(string key,string name,string publisher,string version) {
        name=name.Trim();
        if(publisher.Equals("NVIDIA Corporation",StringComparison.OrdinalIgnoreCase)){
            if(Regex.IsMatch(name,@"^(?:NVIDIA App|Приложение NVIDIA)(?: \d+(?:\.\d+)*)?$",RegexOptions.IgnoreCase))return "Nvidia.NvidiaApp";
            if(Regex.IsMatch(name,@"^NVIDIA Broadcast(?: \d+(?:\.\d+)*)?$",RegexOptions.IgnoreCase))return "Nvidia.Broadcast";
        }
        if(publisher.StartsWith("Advanced Micro Devices",StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(name,@"^AMD Software(?:: Adrenalin Edition)?(?: \d+(?:\.\d+)*)?$",RegexOptions.IgnoreCase))return "AMD.Adrenalin";
        if(OfficeSuite.IsMatch(key) && publisher.StartsWith("Microsoft",StringComparison.OrdinalIgnoreCase))return Office;
        var browser=FirefoxName.Match(name);
        if(browser.Success && (publisher.StartsWith("Mozilla",StringComparison.OrdinalIgnoreCase)||
            key.StartsWith("Mozilla Firefox",StringComparison.OrdinalIgnoreCase))){
            var channel=browser.Groups[1].Value;
            var id=channel.Equals("Developer Edition",StringComparison.OrdinalIgnoreCase)?"Mozilla.Firefox.DeveloperEdition":
                channel.Length>0||version.EndsWith("esr",StringComparison.OrdinalIgnoreCase)||
                Regex.IsMatch(key,@"\bESR\b",RegexOptions.IgnoreCase)?"Mozilla.Firefox.ESR":"Mozilla.Firefox";
            var locale=browser.Groups[2].Value;
            if(locale!=""&&!locale.Equals("en-US",StringComparison.OrdinalIgnoreCase))id+="."+locale;
            return id;
        }
        if(key=="7-Zip" && name.StartsWith("7-Zip ",StringComparison.OrdinalIgnoreCase))return "7zip.7zip";
        string known;
        if(KnownNames.TryGetValue(name,out known))return known;
        // Match a trailing version only when Windows reports that exact version.
        if(version.Length>0 && name.EndsWith(" "+version,StringComparison.OrdinalIgnoreCase)){
            var plain=Regex.Replace(name.Substring(0,name.Length-version.Length-1),@" (?:version|версия)$","",RegexOptions.IgnoreCase);
            if(KnownNames.TryGetValue(plain,out known))return known;
        }
        return null;
    }

    static void CheckUninstallKeys(Dictionary<string,string> result,RegistryHive hive,RegistryView view) {
        using(var root=RegistryKey.OpenBaseKey(hive,view))
        using(var list=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall")) {
            if(list==null)return;
            foreach(string key in list.GetSubKeyNames()) {
                try {
                    using(var app=list.OpenSubKey(key)) {
                        if(app==null || Convert.ToString(app.GetValue("SystemComponent"))=="1")continue;
                        var name=app.GetValue("DisplayName") as string;
                        if(String.IsNullOrWhiteSpace(name))continue;
                        var id=app.GetValue("WinGetPackageIdentifier") as string;
                        var version=app.GetValue("DisplayVersion") as string??"";
                        if(!ValidId(id))id=RegisteredId(key,name,app.GetValue("Publisher") as string??"",version);
                        if(id!=null)AddProduct(result,id,version);
                    }
                } catch(UnauthorizedAccessException){} catch(IOException){} catch(System.Security.SecurityException){}
            }
        }
    }

    public static Dictionary<string,string> RegisteredApps() {
        var records=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
            foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
                try { CheckUninstallKeys(records,hive,view); }
                catch(UnauthorizedAccessException){} catch(IOException){} catch(System.Security.SecurityException){}
        // Office Click-to-Run may have no corresponding WinGet export entry.
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
            try {
                using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view))
                using(var office=root.OpenSubKey(@"Software\Microsoft\Office\ClickToRun\Configuration")){
                    if(office==null)continue;
                    var products=office.GetValue("ProductReleaseIds") as string??"";
                    foreach(var sku in products.Split(','))
                        if(OfficeSuite.IsMatch(sku.Trim()))AddProduct(records,Office,office.GetValue("ClientVersionToReport") as string);
                }
            } catch(UnauthorizedAccessException){} catch(IOException){} catch(System.Security.SecurityException){}
        return records;
    }

    public static Dictionary<string,string> Installed(string temp,System.Threading.CancellationToken cancel) {
        var path=Path.Combine(temp,Guid.NewGuid().ToString("N")+".json");
        try {
            Winget("export --include-versions --output \""+path+"\"",false,45000,cancel);
            return ReadInstalled(File.ReadAllText(path));
        } finally { if(File.Exists(path))File.Delete(path); }
    }
}
