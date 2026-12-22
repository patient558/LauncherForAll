$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$target=Join-Path $PWD 'build\Проверка пути LFA'
$reg='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\LauncherForAll'
$start=Join-Path ([Environment]::GetFolderPath('Programs')) 'LauncherForAll.lnk'
$desktop=Join-Path ([Environment]::GetFolderPath('Desktop')) 'LauncherForAll.lnk'
foreach ($path in @($reg,$start,$desktop,$target)){
    if(Test-Path -LiteralPath $path){throw "Existing installation or test data: $path"}
}
$process=Start-Process -FilePath '.\LauncherForAll-Setup.exe' -WindowStyle Hidden -ArgumentList "/S /D=$target" -PassThru -Wait
if ($process.ExitCode -ne 0){throw 'Setup failed'}
$installed=(Get-ItemProperty -LiteralPath $reg).InstallLocation
if($installed -ne $target){throw "Unexpected installation path: $installed"}
$uninstall=Join-Path $target 'Uninstall-LFA.exe'
try {
    if(!(Test-Path -LiteralPath $start)){throw 'Missing Start menu shortcut'}
    foreach($name in 'LauncherForAll.exe','Microsoft.Web.WebView2.Core.dll','WebView2Loader.dll','LauncherForAll.exe.config','Microsoft.Web.WebView2.WinForms.dll'){
        if((Get-FileHash -LiteralPath (Join-Path $target $name)).Hash -ne (Get-FileHash -LiteralPath (Join-Path 'LauncherForAll' $name)).Hash){throw "Mismatch: $name"}
    }
    Write-Output "Installation verified at $installed"
    $lock=[IO.File]::OpenRead((Join-Path $target 'WebView2Loader.dll'))
    try {
        $blocked=Start-Process -FilePath '.\LauncherForAll-Setup.exe' -WindowStyle Hidden -ArgumentList "/S /D=$target" -PassThru -Wait
        if($blocked.ExitCode -ne 32){throw "Unexpected result for locked DLL: $($blocked.ExitCode)"}
    } finally { $lock.Dispose() }
    Write-Output 'Locked file detected before update'
    $update=Start-Process -FilePath '.\LauncherForAll-Setup.exe' -WindowStyle Hidden -ArgumentList "/S /D=$target" -PassThru -Wait
    if($update.ExitCode -ne 0){throw 'Update failed'}
    Write-Output 'Update after file release verified'
} finally {
    $result=Start-Process -FilePath $uninstall -WindowStyle Hidden -ArgumentList '/S' -Wait -PassThru
    if($result.ExitCode -ne 0){throw 'Uninstaller failed'}
}
Start-Sleep -Seconds 1
foreach ($path in @($reg,$start,$desktop,$target)){
    if(Test-Path -LiteralPath $path){throw "Unexpected remnant: $path"}
}
Write-Output 'Uninstallation verified'
