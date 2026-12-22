$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
& "$PSScriptRoot\build.ps1"
if(!(Test-Path 'build/nsis-3.13/Bin/makensis.exe')){
    $nsisHash='BA63DFFC4410EE89193E1CB5A41989991BD77C61068DA17E3156D136B7B0B3D8'
    $nsisUrls=@(
        'https://downloads.sourceforge.net/project/nsis/NSIS%203/3.13/nsis-3.13.zip',
        'https://github.com/egoist/mygo/releases/download/nsis-3.13/nsis-3.13.zip'
    )
    $verified=$false
    foreach($url in $nsisUrls){
        try {
            Invoke-WebRequest $url -OutFile build/nsis.zip -UseBasicParsing
            if((Get-FileHash build/nsis.zip).Hash -eq $nsisHash){$verified=$true;break}
        } catch { }
    }
    if(!$verified){throw 'NSIS checksum failed for every download source'}
    Expand-Archive build/nsis.zip build -Force
}
& '.\build\nsis-3.13\Bin\makensis.exe' /V3 installer.nsi
if($LASTEXITCODE){throw 'Installer compilation failed'}
