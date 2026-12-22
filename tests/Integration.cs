using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using Microsoft.Web.WebView2.Core;
partial class Launcher {
    async Task Shot(string name){
        await Task.Delay(400);
        using(var file=File.Create("build/"+name+".png"))
            await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
    }
    async Task AssertUI(string js,int count=1){
        string actual="";
        for(int i=0;i<count;i++){
            actual=await web.CoreWebView2.ExecuteScriptAsync("(()=>{try{return !!("+js+")}catch(e){return String(e)}})()");
            if(actual=="true"){File.AppendAllText("build/ui.log","OK "+js+"\n");return;}
            await Task.Delay(200);
        }
        throw new Exception(js+" → "+actual+"\n"+await web.CoreWebView2.ExecuteScriptAsync("document.body.innerText.slice(0,1000)"));
    }
    async Task Script(string js){await web.CoreWebView2.ExecuteScriptAsync(js);}
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool PrintWindow(IntPtr window,IntPtr dc,uint flags);
    void FrameShot(string name){
        using(var image=new Bitmap(Width,Height)){
            using(var g=Graphics.FromImage(image)){
                var dc=g.GetHdc();
                try {PrintWindow(Handle,dc,2);} finally {g.ReleaseHdc(dc);}
            }
            image.Save("build/"+name+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    async Task TestWindow(){
        var original=Bounds;
        var client=RectangleToScreen(ClientRectangle);
        File.AppendAllText("build/ui.log","Window "+Bounds+" Client "+client+"\n");
        if(!Screen.FromHandle(Handle).WorkingArea.Contains(Bounds)) throw new Exception("Window outside work area");
        if(client.Top-Top!=client.Left-Left || web.Bounds!=ClientRectangle) throw new Exception("Extra caption");
        foreach(var hit in new[]{new[]{Width/2,1,12},new[]{1,Height/2,10},new[]{Width-2,Height/2,11},new[]{Width/2,Height-2,15},new[]{1,1,13},new[]{Width-2,1,14},new[]{1,Height-2,16},new[]{Width-2,Height-2,17}}){
            int p=((Top+hit[1])<<16)|((Left+hit[0])&65535);
            int result=(int)SendMessage(Handle,0x84,IntPtr.Zero,(IntPtr)p);
            if(result!=hit[2]) throw new Exception("Resize hit expected "+hit[2]+", got "+result);
        }
        await AssertUI("sys.nativeDrag && ['header','.brand'].every(s=>getComputedStyle($(s)).webkitAppRegion==='drag')");
        await AssertUI("$$('header button,header .search').every(el=>getComputedStyle(el).webkitAppRegion==='no-drag')");
        const int WM_NCLBUTTONDBLCLK=0xA3, HTCAPTION=2;
        var pos=(IntPtr)(((Top+40)<<16)|((Left+70)&65535));
        for(int i=0;i<2;i++) {
            if(i==0) await Script("$('#maximize').click()");
            else SendMessage(Handle,WM_NCLBUTTONDBLCLK,(IntPtr)HTCAPTION,pos);
            await AssertUI("$('#maximize').classList.contains('restore')",15);
            var area=Screen.FromHandle(Handle).WorkingArea;
            client=RectangleToScreen(ClientRectangle);
            File.AppendAllText("build/ui.log","Maximized client "+client+" Work area "+area+"\n");
            if(WindowState!=FormWindowState.Maximized || area!=client) throw new Exception("Maximize failed");
            if(i==0) await Script("$('#maximize').click()");
            else SendMessage(Handle,WM_NCLBUTTONDBLCLK,(IntPtr)HTCAPTION,pos);
            await AssertUI("!$('#maximize').classList.contains('restore')",15);
            if(WindowState!=FormWindowState.Normal || Bounds!=original) throw new Exception("Restore failed "+Bounds);
        }
        Size=MinimumSize;
        await Task.Delay(350);
        await AssertUI("$('#closeWindow').getBoundingClientRect().right<=innerWidth && search.offsetWidth>150");
        await AssertUI("$$('article').every(card=>card.scrollWidth<=card.clientWidth && card.querySelector('footer').scrollWidth<=card.querySelector('footer').clientWidth)");
        await AssertUI("$('nav').scrollHeight<=$('nav').clientHeight");
        await Shot("compact");
        Bounds=original;
        await Script("$('#minimize').click()");
        await Task.Delay(400);
        if(WindowState!=FormWindowState.Minimized) throw new Exception("Minimize failed");
        WindowState=FormWindowState.Normal;
        bool closing=false;
        FormClosingEventHandler cancelClose=(s,e)=>{closing=true;e.Cancel=true;};
        FormClosing+=cancelClose;
        try {
            await Script("$('#closeWindow').click()");
            await Task.Delay(350);
            if(!closing) throw new Exception("Close command failed");
        } finally { FormClosing-=cancelClose; }
        File.AppendAllText("build/ui.log","OK native resize, maximize, restore, caption double-click, minimize, close request\n");
    }
    async Task TestCatalogUI(){
        await AssertUI("!checking&&lastCheck>0",240);
        var parsed=Packages.ReadInstalled(@"{""Sources"":[{""Packages"":[{""PackageIdentifier"":""Example.App"",""Version"":""1.2""},{""PackageIdentifier"":""...""}]}]}");
        if(parsed.Count!=1 || parsed["example.app"]!="1.2")throw new Exception("Installed ID or version mismatch");
        File.AppendAllText("build/ui.log","Inventory "+await web.CoreWebView2.ExecuteScriptAsync("scanNote")+"\n");
        await AssertUI("scanNote.startsWith('Совпадений в каталоге')");
        await AssertUI("$$('article').every(el=>!!el.querySelector('.installed')===installed.has(el.dataset.id.toLowerCase()))");
        await Script("prefs.theme='dark';theme();go('Каталог');search.value='firefox';search.oninput()");
        await AssertUI("$('article').dataset.id==='Mozilla.Firefox'");
        var local=Packages.RegisteredApps();
        if(local.ContainsKey("Mozilla.Firefox"))await AssertUI("!!$('article .installed') && $('article .installed').title.includes(installed.get('mozilla.firefox'))");
        await Shot("firefox");
        await AssertUI("['NVIDIA App','nvidia','nViDiA aPp','nvidiaapp','nvidia-app','NV app','GeForce Experience','нвидиа апп','драйверы nvidia'].every(q=>{search.value=q;search.oninput();return $('article')?.dataset.id==='Nvidia.NvidiaApp'})");
        await AssertUI("['NVIDIA Broadcast','amd adrenalin','intel dsa','ghub','synapse','gpu z','ddu'].every((q,i)=>{search.value=q;search.oninput();return $('article')?.dataset.id===['Nvidia.Broadcast','AMD.Adrenalin','Intel.IntelDriverAndSupportAssistant','Logitech.GHUB','RazerInc.RazerInstaller.Synapse4','TechPowerUp.GPU-Z','Wagnardsoft.DisplayDriverUninstaller'][i]})");
        await AssertUI("(search.value='video-card',search.oninput(),!!document.querySelector('[data-id=\"TechPowerUp.GPU-Z\"]'))");
        await Script("search.value='NVIDIA';search.oninput()");
        await AssertUI("$('article img').naturalWidth>0 && $('article').dataset.id==='Nvidia.NvidiaApp'",15);
        if(local.ContainsKey("Nvidia.NvidiaApp"))await AssertUI("!!$('article .installed') && $('article .installed').title.includes(installed.get('nvidia.nvidiaapp'))");
        await Shot("nvidia");
        await Script("$('article .install').click()");
        await AssertUI("!!$('#install')&&$('#review').textContent.includes('us.download.nvidia.com')&&$('#review').textContent.includes('NVIDIA_app_v')",20);
        await Shot("nvidia-detail");
        await Script("dlg.close();search.value='GeForce NOW';search.oninput()");
        await AssertUI("$('article').dataset.id==='Nvidia.GeForceNow'");
        await Script("go('Утилиты');search.value='NVIDIA App';render()");
        await AssertUI("$('article').dataset.id==='Nvidia.NvidiaApp'");
        await Script("go('Каталог')");
        await AssertUI("['office','Microsoft Office','пакет программ office','офис','майкрософт офис','Microsoft 365','Word','Excel','PowerPoint','Office 2024'].every(q=>{search.value=q;search.oninput();return $('article')?.dataset.id===OFFICE})");
        await Script("search.value='office';search.oninput()");
        await AssertUI("$$('article').filter(x=>x.dataset.id===OFFICE).length===1 && $('article img').naturalWidth>0",15);
        if(local.ContainsKey(Packages.Office))await AssertUI("!!$('article .installed')");
        await Shot("office-search");
        await Script("$('article .install').click()");
        await AssertUI("!!$('#officePortal')&&!!$('#officeSetup')");
        await Shot("office");
        await Script("$('#officeSetup').click()");
        await AssertUI("!!$('#install')&&$('#review').textContent.includes('officecdn.microsoft.com')&&$('#review').textContent.includes('Только загрузчик')",100);
        await Shot("office-review");
        await Script("dlg.close();go('Работа')");
        await AssertUI("(search.value='Office',render(),$('article').dataset.id===OFFICE)");
        await Script("go('Каталог')");
        await Script(@"prefs.theme='dark';theme();window.firstIcons=0;window.startSearch=performance.now();
            for(const q of ['m','mic','git','java','git']){search.value=q;search.oninput()}
            Promise.all($$('article img').slice(0,9).map(im=>im.decode())).then(()=>window.firstIcons=performance.now()-window.startSearch)");
        await AssertUI("firstIcons>0&&$$('article').slice(0,9).every(x=>x.querySelector('img')?.naturalWidth>0)",15);
        File.AppendAllText("build/ui.log","5 searches and 9 icons decoded, ms "+await web.CoreWebView2.ExecuteScriptAsync("Math.round(firstIcons)")+"\n");
        await Shot("search");
        await Script("go('Каталог')");
        await Script("$('.modes button:last-child').click()");
        await AssertUI("['.star','.install','footer .meta'].every(q=>new Set($$('.compact '+q).map(x=>x.getBoundingClientRect().left)).size===1)");
        await Shot("list");
        await Script("$('.modes button:first-child').click();window.originalPC=installed;installed=new Map([['google.chrome','123.4'],['7zip.7zip','24']]);go('Каталог');$('#filters').click();$('#onPC').click();$('#apply').click()");
        await AssertUI("$$('article').length===2 && $$('.installed').length===2 && $('.installed').title.includes('123.4')");
        await Script("$('#reset').click();$('#starter').click()");
        await AssertUI("!$('.pick input').checked");
        await Script("dlg.close();pick([info(OFFICE)],true)");
        await AssertUI("!$('.pick input').checked && $('#checkApps').disabled");
        await Script("dlg.close();installed=window.originalPC;delete window.originalPC;go('Каталог')");
        await Script(@"window.badImages=0;window.iconDone=false;
            (async()=>{const files=Array.from(new Set(Object.values(bundledIcons)));
                while(files.length)await Promise.all(files.splice(0,40).map(async src=>{
                    const im=new Image();im.src=src;try{await im.decode()}catch{badImages++}
                }));window.iconDone=true})()");
        await AssertUI("iconDone",180);
        await AssertUI("badImages===0");
        await Script(@"remoteIcons['test.icon']=['icons/java.png'];content.innerHTML=badge({id:'Test.Icon',name:'Test'})+badge({id:'Test.Icon',name:'Test'});watchBadges()");
        await AssertUI("iconCache.has('test.icon')&&$$('#content img').length===2&&activeIcons.size===0",25);
        await Script(@"window.wasCancelled=false;call('icon',{id:'Test.Stale'}).catch(()=>window.wasCancelled=true);call('cancelIcon',{id:'test.stale'})");
        await AssertUI("window.wasCancelled",20);
        await Script(@"delete remoteIcons['test.icon'];iconCache.delete('test.icon');go('Каталог')");
    }
    async void TestUI(object sender, CoreWebView2NavigationCompletedEventArgs e){
        try {
            File.WriteAllText("build/ui.log","Navigation "+e.IsSuccess+" "+e.WebErrorStatus+"\n");
            await AssertUI("document.querySelectorAll('article').length>0",30);
            await AssertUI("apps.length>15000",65);
            await AssertUI("apps[0].id==='Google.Chrome'&&apps.slice(0,30).some(a=>a.id==='Yandex.Browser')&&apps.slice(0,30).some(a=>a.id==='Oracle.JavaRuntimeEnvironment')");
            await AssertUI("apps.slice(0,165).every(a=>!!bundledIcons[a.id.toLowerCase()])");
            await AssertUI("Array.from(document.images).slice(0,30).every(a=>a.naturalWidth>0)",15);
            await TestCatalogUI();
            await Script("prefs.theme='light';theme();");
            await Shot("catalog");
            FrameShot("frame-light");
            await Script("prefs.theme='dark';theme()");
            await Shot("dark");
            FrameShot("frame");
            await TestWindow();
            await Script("$('#more').click();$('#more').click();$('#more').click()");
            await AssertUI("$$('article img').slice(0,165).filter(x=>x.naturalWidth>0).length===165",25);
            await Script("go('Браузеры')");
            await AssertUI("$$('article').length===48");
            await Script("go('Каталог')");
            await AssertUI("(search.value='PowerToys',search.oninput(),!!document.querySelector('[data-id=\"Microsoft.PowerToys\"]'))");
            await AssertUI("!!$('article img') && $('article img').naturalWidth>0",30);
            await Script("prefs.icons=false;search.value='yandex';search.oninput()");
            await AssertUI("$$('article img').length>=4 && $$('article img').every(x=>x.naturalWidth>0)",15);
            await Shot("yandex");
            await Script("search.value='java';search.oninput()");
            await AssertUI("$('article').dataset.id==='Oracle.JavaRuntimeEnvironment'&&$('article img').naturalWidth>0",15);
            await Shot("java");
            await Script("prefs.icons=true;go('Каталог');$('section').scrollTop=560");
            await Shot("scroll");
            await Script("prefs.theme='light';theme()");
            await Script("go('Каталог');$('#theme').click();search.value='QbItToRrEnT';search.oninput();$('article .star').click();$('article .install').click()");
            await AssertUI("!!$('#install')",100);
            await Shot("detail");
            await AssertUI("$('#version').length>2",30);
            await Script("$('#build').value='lt12';$('#build').onchange()");
            await AssertUI("$('#review').textContent.includes('_lt12_')",100);
            await Script("dlg.close();go('Избранное')");
            await AssertUI("$$('article').length===1 && fav('qBittorrent.qBittorrent')");
            var loaded=LoadPrefs(profile);
            if(loaded.favorites.Length!=1 || loaded.favorites[0]!=Packages.Qbt) throw new Exception("Persistence failed");
            var backup=Path.Combine(temp,"Избранное.json");
            Save(backup,new {format="LauncherForAll/1",loaded.favorites});
            if(LoadPrefs(backup).favorites[0]!=Packages.Qbt) throw new Exception("Export failed");
            await Script("go('Каталог');$('#filters').click();$('#kind').value='open';$('#apply').click()");
            await AssertUI("$$('article').length>10 && $$('article').length<32");
            await Script("go('Каталог');discover('https://github.com/ip7z/7zip')");
            await AssertUI("!!$('#asset') && $('#install').disabled && $('#asset').length>2",70);
            await Shot("github");
            await Script("dlg.close();go('Каталог');$('#starter').click();$$('.pick input').forEach((el,i)=>el.checked=[0,1,2,4].includes(i));$('.picklist').onchange();$('#checkApps').click()");
            await AssertUI("!!$('#startBatch')&&$('#startBatch').disabled&&!!$('#trust')",100);
            await Script("$('#trust').click()");
            await AssertUI("!$('#startBatch').disabled");
            await Shot("batch");
            File.AppendAllText("build/ui.log","PASS\n");
        } catch(Exception ex){File.AppendAllText("build/ui.log",ex.ToString());}
        finally {Close();}
    }
}


