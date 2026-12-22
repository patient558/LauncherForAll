using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("LauncherForAll")]
[assembly: System.Reflection.AssemblyProduct("LauncherForAll (LFA)")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
public class Preferences {
    public string[] favorites=new string[0];
    public string theme="system";
    public bool list, icons=true;
}
public class Request {
    public int n;
    public string op,id,version,q,token;
    public bool lt12,dark,acceptGitHub;
    public Preferences prefs;
}

partial class Launcher : Form {
    const string Origin="https://lfa.invalid/";
    readonly WebView2 web=new WebView2();
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=16000000};
    readonly Dictionary<string,AppInfo> catalog;
    readonly Dictionary<string,Package> ready=new Dictionary<string,Package>();
    readonly Dictionary<string,CancellationTokenSource> iconRequests=new Dictionary<string,CancellationTokenSource>(StringComparer.OrdinalIgnoreCase);
    readonly CancellationTokenSource lifetime=new CancellationTokenSource();
    static readonly string temp=Path.Combine(Path.GetTempPath(),"LauncherForAll-"+Guid.NewGuid().ToString("N"));
#if TEST
    readonly string profile=Path.Combine(temp,"LauncherForAll.json");
#else
    readonly string profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LauncherForAll","LauncherForAll.json");
#endif
    static Process browser;
    CancellationTokenSource running=null;
    string current=null;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr handle,int attr,ref int value,int size);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
    bool nativeDrag, maximized;

    // Keep the system resize frame, system menu and taskbar controls.
    protected override CreateParams CreateParams {
        get {
            const int WS_CAPTION=0x00C00000;
            var cp=base.CreateParams;
            cp.Style&=~WS_CAPTION;
            return cp;
        }
    }

    protected override void WndProc(ref Message m) {
        const int WM_GETMINMAXINFO=0x24;
        base.WndProc(ref m);
        if(m.Msg==WM_GETMINMAXINFO) {
            // Without WS_CAPTION Windows would maximize over the taskbar.
            var monitor=Screen.FromHandle(m.HWnd);
            var work=monitor.WorkingArea;
            int border=(Width-ClientSize.Width)/2;
            // MINMAXINFO.ptMaxSize, followed by ptMaxPosition relative to this monitor.
            Marshal.WriteInt32(m.LParam,8,work.Width+2*border);
            Marshal.WriteInt32(m.LParam,12,work.Height+2*border);
            Marshal.WriteInt32(m.LParam,16,work.Left-monitor.Bounds.Left-border);
            Marshal.WriteInt32(m.LParam,20,work.Top-monitor.Bounds.Top-border);
        }
    }

    protected override void OnResize(EventArgs e) {
        base.OnResize(e);
        bool zoom=WindowState==FormWindowState.Maximized;
        if(WindowState!=FormWindowState.Minimized && maximized!=zoom) {
            maximized=zoom;
            if(web!=null) Send(new {maximized});
        }
    }

    void WindowCommand(string action) {
        switch(action) {
        case "minimize": WindowState=FormWindowState.Minimized; break;
        case "maximize": WindowState=maximized ? FormWindowState.Normal : FormWindowState.Maximized; break;
        case "close": BeginInvoke(new Action(Close)); break;
        case "drag":
            if(!nativeDrag && (MouseButtons & MouseButtons.Left)!=0) {
                var p=Cursor.Position;
                ReleaseCapture();
                SendMessage(Handle,0xA1,(IntPtr)2,(IntPtr)((p.Y<<16)|(p.X&0xffff)));
            }
            break;
        }
    }

    static readonly System.Resources.ResourceManager artwork=new System.Resources.ResourceManager("artwork",typeof(Launcher).Assembly);
    static Stream Asset(string path) {
        if(path.StartsWith("art/",StringComparison.Ordinal)){
            var bytes=artwork.GetObject(path.Substring(4),System.Globalization.CultureInfo.InvariantCulture) as byte[];
            return bytes==null?null:new MemoryStream(bytes,false);
        }
        return Assembly.GetExecutingAssembly().GetManifestResourceStream(path);
    }
    public static AppInfo[] Catalog() {
        using(var reader=new StreamReader(Asset("catalog.json"))){
            var apps=new JavaScriptSerializer().Deserialize<AppInfo[]>(reader.ReadToEnd());
            Packages.ApplyPublisherVersions(apps);
            return apps;
        }
    }
    public Launcher() {
        #if TEST
        profile=Path.Combine(temp,"test-settings.json");
        Opacity=0;
        ShowInTaskbar=false;
#endif
        catalog=Catalog().ToDictionary(a=>a.id,StringComparer.OrdinalIgnoreCase);
        Text="LauncherForAll (LFA)";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.None;
        // Measure DPI without creating a default-sized window before CenterScreen runs.
        float scale; using(var g=Graphics.FromHwnd(IntPtr.Zero)) scale=g.DpiX/96f;
        var area=Screen.PrimaryScreen.WorkingArea;
        MinimumSize=new Size(Math.Min((int)(860*scale),area.Width),Math.Min((int)(595*scale),area.Height));
        Size=new Size(Math.Min((int)(1280*scale),(int)(area.Width*.96)),Math.Min((int)(921*scale),(int)(area.Height*.95)));
        web.Dock=DockStyle.Fill;
        Controls.Add(web);
        FormClosing+=(sender,e)=>{
            if(running!=null && e.CloseReason==CloseReason.UserClosing) {
                e.Cancel=true;
                MessageBox.Show(this,"Дождитесь выхода установщика или отмените скачивание в разделе «Загрузки».","LauncherForAll");
            }
        };
        Shown+=Initialize;
        FormClosed+=(sender,e)=>{
            lifetime.Cancel();
            foreach(var request in iconRequests.Values)request.Cancel();
        };
    }
    async void Initialize(object sender,EventArgs e) {
        try {
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(temp,"WebView"));
            await web.EnsureCoreWebView2Async(env);
            var core=web.CoreWebView2;
            browser=Process.GetProcessById((int)core.BrowserProcessId);
            core.Settings.AreDefaultContextMenusEnabled=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.AreBrowserAcceleratorKeysEnabled=false;
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.IsZoomControlEnabled=false;
            core.Settings.IsStatusBarEnabled=false;
            try { core.Settings.IsNonClientRegionSupportEnabled=true; nativeDrag=true; }
            catch(NotImplementedException) { /* Older WebView2 runtimes use the mouse fallback. */ }
            core.NavigationStarting+=(s,a)=>a.Cancel=a.Uri!=Origin;
            core.NewWindowRequested+=(s,a)=>a.Handled=true;
            core.AddWebResourceRequestedFilter(Origin+"*",CoreWebView2WebResourceContext.All);
            core.WebResourceRequested+=(s,a)=>{
                var path=a.Request.Uri.StartsWith(Origin,StringComparison.Ordinal)?a.Request.Uri.Substring(Origin.Length):"-";
                if(path=="") path="index.html";
                var stream=Asset(path);
                string type=path.EndsWith(".js")?"application/javascript":path.EndsWith(".css")?"text/css":path.EndsWith(".svg")?"image/svg+xml":path.EndsWith(".png")?"image/png":"text/html";
                if(path.StartsWith("art/")){
                    var ext=Path.GetExtension(path).TrimStart('.');
                    type="image/"+(ext=="jpg"?"jpeg":ext=="ico"?"x-icon":ext);
                }
                var cache=type.StartsWith("image/")?"private, max-age=86400, immutable":"no-store";
                a.Response=env.CreateWebResourceResponse(stream,stream!=null?200:404,stream!=null?"OK":"Not found","Content-Type: "+type+"\r\nCache-Control: "+cache);
            };
            core.WebMessageReceived+=Message;
#if TEST
            core.NavigationCompleted+=TestUI;
#endif
            core.Navigate(Origin);
        } catch(Exception ex) {
#if TEST
            File.WriteAllText("ui-failure.txt",ex.ToString());
#else
            MessageBox.Show("Не удалось открыть интерфейс. Проверьте Microsoft Edge WebView2.\n"+ex.Message,"LauncherForAll");
#endif
            Close();
        }
    }

    public static Preferences Sanitize(Preferences p) {
        if(p==null||p.favorites==null||p.favorites.Length>500||!p.favorites.All(x=>Packages.ValidId(x)||Packages.WebLink(x)))
            throw new Exception("Некорректный список приложений. Ожидается до 500 ID WinGet или HTTPS-ссылок.");
        p.favorites=p.favorites.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(p.theme!="light"&&p.theme!="dark") p.theme="system";
        return p;
    }
    Preferences LoadPrefs(string path) {
        if(new FileInfo(path).Length>262144) throw new Exception("Файл избранного слишком большой.");
        var data=File.ReadAllText(path);
        if(!json.Deserialize<Dictionary<string,object>>(data).ContainsKey("favorites")) throw new Exception("Это не список LauncherForAll.");
        return Sanitize(json.Deserialize<Preferences>(data));
    }
    void Save(string path,object data) {
        var staging=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(staging,json.Serialize(data));
            if(File.Exists(path)) File.Replace(staging,path,null); else File.Move(staging,path);
        } finally {File.Delete(staging);}
    }
    AppInfo App(string id) {
        if(!Packages.ValidId(id)) throw new Exception("Некорректный ID");
        AppInfo a;
        return catalog.TryGetValue(id,out a)?a:new AppInfo{id=id,name=id,cat="WinGet"};
    }
    void Send(object message) {
        if(!IsDisposed && !web.IsDisposed && web.CoreWebView2!=null)
            web.CoreWebView2.PostWebMessageAsJson(json.Serialize(message));
    }
    async void Message(object sender,CoreWebView2WebMessageReceivedEventArgs e) {
        if(e.Source!=Origin) return;
        var req=json.Deserialize<Request>(e.WebMessageAsJson);
        try {
            await Task.Yield();
            var result=await Dispatch(req);
            Send(new {req.n,result});
        } catch(Exception ex) { Send(new {req.n,error=ex.Message}); }
    }
    async Task<object> Dispatch(Request r) {
        switch(r.op) {
        case "init":
            var prefs=new Preferences();string warning=null;
            if(File.Exists(profile)) {
                try {prefs=LoadPrefs(profile);}
                catch {warning="Файл LauncherForAll.json повреждён. Перед изменениями сохраните его копию.";}
            }
            const string reg=@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            int build=Int32.Parse((string)Registry.GetValue(reg,"CurrentBuildNumber","0"));
            var os="Windows "+(build>=22000?"11":"10");
            var edition=(string)Registry.GetValue(reg,"EditionID","");
            if(edition=="Professional") os+=" Pro"; else if(edition=="Core") os+=" Home";
            string arch=Packages.Architecture;
            return new {prefs,warning,apps=catalog.Values.ToArray(),verified=Packages.PublisherIds(),os,arch,build,maximized,nativeDrag};
        case "window": WindowCommand(r.id); return null;
        case "caption":
            int value=r.dark?1:0;
            DwmSetWindowAttribute(Handle,20,ref value,4);
            int color=r.dark?0x1a1410:0xf9f6f4; // COLORREF for the header background
            DwmSetWindowAttribute(Handle,35,ref color,4);
            return null;
        case "save": Directory.CreateDirectory(Path.GetDirectoryName(profile)); Save(profile,Sanitize(r.prefs)); return null;
        case "export":
            using(var dlg=new SaveFileDialog {Filter="Избранное LauncherForAll|*.json",FileName="Мои программы.json",RestoreDirectory=true}){
                if(dlg.ShowDialog(this)!=DialogResult.OK) return false;
                if(String.Equals(dlg.FileName,profile,StringComparison.OrdinalIgnoreCase)) throw new Exception("Выберите отдельный файл для резервной копии.");
                Save(dlg.FileName,new {format="LauncherForAll/1",Sanitize(r.prefs).favorites});return true;
            }
        case "import":
            using(var dlg=new OpenFileDialog {Filter="Избранное LauncherForAll|*.json",RestoreDirectory=true}){
                return dlg.ShowDialog(this)==DialogResult.OK?LoadPrefs(dlg.FileName).favorites:null;
            }
        case "index": return await Task.Run(()=>Packages.Index());
        case "officePortal":
#if !TEST
            Process.Start(new ProcessStartInfo("https://m365.cloud.microsoft/apps"){UseShellExecute=true});
#endif
            return null;
        case "registered": return await Task.Run(()=>Packages.RegisteredApps());
        case "installed": return await Task.Run(()=>Packages.Installed(temp,lifetime.Token));
        case "cancelIcon":
            CancellationTokenSource pendingIcon;
            if(iconRequests.TryGetValue(r.id,out pendingIcon))pendingIcon.Cancel();
            return null;
        case "icon":
            if(iconRequests.ContainsKey(r.id))return null;
            using(var lookup=new CancellationTokenSource()){
                iconRequests.Add(r.id,lookup);
                try { return await Task.Run(()=>Packages.IconHint(r.id,lookup.Token)); }
                finally { iconRequests.Remove(r.id); }
            }
        case "github": return await Task.Run(()=>Packages.Repos(r.q));
        case "links":
            var links=await Task.Run(()=>Packages.Links(r.q));
            if(ready.Count>600) foreach(var token in ready.Keys.Take(200).ToArray()) ready.Remove(token);
            foreach(var item in links) ready[item.token]=item;
            return links;
        case "size":
            Package itemToMeasure;
            if(!ready.TryGetValue(r.token,out itemToMeasure)) throw new Exception("Выберите файл заново.");
            return itemToMeasure.bytes=await Task.Run(()=>Packages.Size(new Uri(itemToMeasure.url)));
        case "search": return await Task.Run(()=>Packages.Search(r.q));
        case "versions": return await Task.Run(()=>Packages.Versions(r.id));
        case "resolve":
            var app=App(r.id);
            var pack=await Task.Run(()=>Packages.Resolve(app,r.version,r.lt12));
            if(ready.Count>600) ready.Remove(ready.Keys.First());
            ready[pack.token]=pack;
            return pack;
        case "cancel":
            if(running!=null && current==r.token) running.Cancel();
            return null;
        case "start":
#if TEST
            throw new Exception("Запуск установщиков в тестах запрещён.");
#else
            Package p;
            if(running!=null||!ready.TryGetValue(r.token,out p)) throw new Exception("Откройте карточку заново.");
            if(p.external&&!r.acceptGitHub)throw new Exception("Подтвердите установку с GitHub.");
            ready.Remove(r.token);
            running=new CancellationTokenSource();
            current=p.token;
            try {
                Action<string,long,long> progress=(stage,done,total)=>{
                    if(!IsDisposed) BeginInvoke(new Action(()=>Send(new {stage,done,total,p.token})));
                };
                return await Task.Run(()=>Packages.Install(p,temp,progress,running.Token));
            } catch(Exception) {
                if(running.IsCancellationRequested) throw new Exception("Загрузка отменена");
                throw;
            } finally {running.Dispose();running=null;current=null;}
#endif
        default: throw new Exception("Неизвестная команда");
        }
    }
    [STAThread] static void Main() {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        System.Net.ServicePointManager.DefaultConnectionLimit=8;
        Directory.CreateDirectory(temp);
        try { using(var window=new Launcher()) Application.Run(window); }
        finally {
            try {if(browser!=null) browser.WaitForExit(4500);} catch {}
            for(int i=0;i<8;i++){
                try {Directory.Delete(temp,true);break;} catch {Thread.Sleep(250);}
            }
        }
    }
}







