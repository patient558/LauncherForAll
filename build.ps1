param([switch]$Test)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$target=if($Test){'build\test'}else{'LauncherForAll'}
New-Item -ItemType Directory -Force $target,"$target\Licenses",build | Out-Null
if (!(Test-Path build/sdk/lib/net462/Microsoft.Web.WebView2.Core.dll)) {
    $version='1.0.4402.50'
    Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -OutFile build/sdk.zip -UseBasicParsing
    if ((Get-FileHash build/sdk.zip).Hash -ne 'CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B') {throw 'WebView2 SDK checksum failed'}
    Expand-Archive build/sdk.zip build/sdk -Force
}
$libs='Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll'
foreach($lib in $libs){Copy-Item "build/sdk/lib/net462/$lib" $target -Force}
Copy-Item build/sdk/runtimes/win-x64/native/WebView2Loader.dll $target -Force
Copy-Item src\LauncherForAll.exe.config $target -Force
Copy-Item build/sdk/LICENSE.txt "$target/Licenses/WebView2.txt"
Copy-Item build/sdk/NOTICE.txt "$target/Licenses/WebView2-Notice.txt"
Copy-Item assets/UniGetUI.txt "$target/Licenses/UniGetUI.txt"
Copy-Item assets/IconSources.txt "$target/Licenses/IconSources.txt"
Copy-Item assets/LUCIDE-LICENSE.txt "$target/Licenses/Lucide.txt"
Copy-Item assets/icons/LICENSE.txt "$target/Licenses/Dashboard-icons.txt"
if(Test-Path README.md){Copy-Item README.md $target}
$refs=@('/r:System.Net.Http.dll','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
foreach($lib in $libs){$refs+="/r:$target\$lib"}
$resources=@('/resource:src\catalog.json,catalog.json','/resource:src\sources.json,sources.json','/resource:assets\artwork.resources,artwork.resources')
foreach($file in (Get-ChildItem assets -File -Recurse)){
    if($file.Extension -in '.svg','.html','.js','.css','.png'){
        $name=$file.FullName.Substring((Resolve-Path assets).Path.Length+1).Replace('\','/')
        $resources+="/resource:$($file.FullName),$name"
    }
}
$common=@('src\Launcher.cs','src\Packages.cs','src\Internet.cs','src\Installed.cs')
$sources=$common
if($Test){$sources+='/define:TEST','tests\Integration.cs'}
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /utf8output /target:winexe /platform:x64 /optimize+ /win32manifest:src\launcher.manifest /win32icon:assets/LFA.ico "/out:$target\LauncherForAll.exe" @refs @resources @sources
if($LASTEXITCODE){throw 'Compilation failed'}
if($Test){
    Copy-Item src\LauncherForAll.exe.config "$target/Checks.exe.config"
    & $csc /nologo /utf8output /target:exe /platform:x64 /main:Checks "/out:$target\Checks.exe" @refs @resources @common tests\Checks.cs
    if($LASTEXITCODE){throw 'Checks compilation failed'}
}


