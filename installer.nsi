Unicode True
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "FileFunc.nsh"
!define APPKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\LauncherForAll"
Name "LauncherForAll (LFA)"
OutFile "LauncherForAll-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\LauncherForAll"
InstallDirRegKey HKCU "${APPKEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
ManifestDPIAware true
VIProductVersion "1.0.0.0"
VIAddVersionKey "ProductName" "LauncherForAll"
VIAddVersionKey "FileDescription" "LauncherForAll (LFA) • Установка"
VIAddVersionKey "FileVersion" "1.0.0.0"
VIAddVersionKey "LegalCopyright" "LauncherForAll"
BrandingText "LauncherForAll 1.0.0 · x64"
!define MUI_ICON "assets\LFA.ico"
!define MUI_UNICON "assets\LFA.ico"
!define MUI_ABORTWARNING
!define MUI_DIRECTORYPAGE_TEXT_TOP "Выберите папку для LauncherForAll на любом доступном диске. Для записи в защищённую папку, например Program Files, Windows запросит права администратора."
!define MUI_PAGE_CUSTOMFUNCTION_PRE DirectoryPre
!define MUI_PAGE_CUSTOMFUNCTION_LEAVE DirectoryLeave
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\LauncherForAll.exe"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!define MUI_FINISHPAGE_RUN_TEXT "Открыть LauncherForAll"
!define MUI_FINISHPAGE_SHOWREADME ""
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Создать ярлык на рабочем столе"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION DesktopShortcut
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_PAGE_CUSTOMFUNCTION_SHOW FinishShow
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Russian"

Var CanWrite
Var IsAdmin
Var ElevatedRetry

; Test the actual destination, including nonstandard protected drives.
; GetTempFileName creates a new file without overwriting existing files.
!macro AccessCheck prefix
Function ${prefix}CheckDirectory
  StrCpy $CanWrite 0
  ClearErrors
  !if "${prefix}" == ""
    CreateDirectory "$INSTDIR"
    IfErrors failed
  !endif
  GetTempFileName $R0 "$INSTDIR"
  IfErrors failed
  Delete "$R0"
  IfErrors failed
  StrCpy $CanWrite 1
  failed:
  ClearErrors
FunctionEnd
!macroend
!insertmacro AccessCheck ""
!insertmacro AccessCheck "un."

; Verify existing binaries without truncating them. A running copy of LFA can
; lock one of the files even if the directory itself is writable.
!macro CheckBinary name
  ${If} ${FileExists} "$INSTDIR\${name}"
    System::Call 'kernel32::CreateFileW(w "$INSTDIR\${name}", i 0x40000000, i 7, p 0, i 3, i 0, p 0) p.r1'
    ${If} $1 == -1
      MessageBox MB_ICONSTOP "Файл ${name} занят или доступен только для чтения. Закройте LauncherForAll, проверьте доступ к файлу и повторите попытку." /SD IDOK
      SetErrorLevel 32
      Abort
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r1)'
  ${EndIf}
!macroend
!macro CheckBinaries
  !insertmacro CheckBinary "LauncherForAll.exe"
  !insertmacro CheckBinary "LauncherForAll.exe.config"
  !insertmacro CheckBinary "WebView2Loader.dll"
  !insertmacro CheckBinary "Microsoft.Web.WebView2.Core.dll"
  !insertmacro CheckBinary "Microsoft.Web.WebView2.WinForms.dll"
!macroend

Function .onInit
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "Нужна 64-разрядная версия Windows 10 или Windows 11."
    Abort
  ${EndIf}
  SetRegView 64
  UserInfo::GetAccountType
  Pop $IsAdmin
  ${GetParameters} $R0
  ClearErrors
  ${GetOptions} $R0 "/LFAElevated" $R1
  ${IfNot} ${Errors}
    StrCpy $ElevatedRetry 1
  ${EndIf}
  ClearErrors
FunctionEnd

Function DirectoryPre
  ; Keep the original /D= path after UAC, without requiring a second click.
  ${If} $ElevatedRetry == 1
  ${AndIf} $IsAdmin == "Admin"
    Call CheckDirectory
    ${If} $CanWrite == 1
      Abort
    ${EndIf}
  ${EndIf}
FunctionEnd

Function DirectoryLeave
  Call CheckDirectory
  ${If} $CanWrite == 1
    Return
  ${EndIf}
  ${If} $IsAdmin != "Admin"
  ${AndIf} $ElevatedRetry != 1
    ClearErrors
    ; NSIS requires /D to be last and unquoted, even for paths with spaces.
    ExecShell "runas" "$EXEPATH" "/LFAElevated /D=$INSTDIR" SW_SHOWNORMAL
    ${IfNot} ${Errors}
      Quit
    ${EndIf}
    MessageBox MB_ICONINFORMATION "Windows не предоставила доступ к папке. Повторите попытку или выберите папку в своём профиле."
  ${Else}
    MessageBox MB_ICONEXCLAMATION "Запись в выбранную папку недоступна. Проверьте путь, права доступа и свободное место или выберите другую папку."
  ${EndIf}
  Abort
FunctionEnd

Function FinishShow
  ; Do not pass an elevated token to the launcher or third-party installers.
  ${If} $IsAdmin == "Admin"
    ShowWindow $mui.FinishPage.Run ${SW_HIDE}
  ${EndIf}
FunctionEnd

Function un.onInit
  Call un.CheckDirectory
  ${If} $CanWrite == 1
    Return
  ${EndIf}
  UserInfo::GetAccountType
  Pop $IsAdmin
  ${IfNot} ${Silent}
  ${AndIf} $IsAdmin != "Admin"
    ClearErrors
    ExecShell "runas" "$INSTDIR\Uninstall-LFA.exe" "" SW_SHOWNORMAL
    ${IfNot} ${Errors}
      Quit
    ${EndIf}
  ${EndIf}
  MessageBox MB_ICONSTOP "Для удаления LauncherForAll нужен доступ к папке установки. Файлы и регистрация сохранены." /SD IDOK
  SetErrorLevel 5
  Abort
FunctionEnd

Function DesktopShortcut
  CreateShortcut "$DESKTOP\LauncherForAll.lnk" "$INSTDIR\LauncherForAll.exe"
FunctionEnd

Section "LauncherForAll"
  SetRegView 64
  ; Silent installs skip the directory-page callbacks. Never trigger UAC silently.
  Call CheckDirectory
  ${If} $CanWrite != 1
    MessageBox MB_ICONSTOP "Не удалось записать файл в выбранную папку. Выберите другую папку или предоставьте права администратора." /SD IDOK
    SetErrorLevel 5
    Abort
  ${EndIf}
  ReadRegStr $0 HKCU "${APPKEY}" "InstallLocation"
  ${If} $0 != "$INSTDIR"
    IfFileExists "$INSTDIR\LauncherForAll.exe" conflict
    IfFileExists "$INSTDIR\Uninstall-LFA.exe" conflict
    IfFileExists "$INSTDIR\WebView2Loader.dll" conflict
    IfFileExists "$INSTDIR\Microsoft.Web.WebView2.Core.dll" conflict
    IfFileExists "$INSTDIR\Microsoft.Web.WebView2.WinForms.dll" conflict
    IfFileExists "$INSTDIR\LauncherForAll.exe.config" conflict
    IfFileExists "$INSTDIR\LFA-Licenses\*.*" conflict
    Goto install
    conflict:
      MessageBox MB_ICONSTOP "В этой папке уже есть файлы с такими именами. Выберите отдельную папку." /SD IDOK
      Abort
  ${EndIf}
  install:
  !insertmacro CheckBinaries
  SetOutPath "$INSTDIR"
  File "LauncherForAll\LauncherForAll.exe"
  File "LauncherForAll\LauncherForAll.exe.config"
  File "LauncherForAll\*.dll"
  SetOutPath "$INSTDIR\LFA-Licenses"
  File "LauncherForAll\Licenses\*.txt"
  File "LauncherForAll\README.md"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall-LFA.exe"
  CreateShortcut "$SMPROGRAMS\LauncherForAll.lnk" "$INSTDIR\LauncherForAll.exe"
  WriteRegStr HKCU "${APPKEY}" "DisplayName" "LauncherForAll (LFA)"
  WriteRegStr HKCU "${APPKEY}" "DisplayVersion" "1.0.0"
  WriteRegStr HKCU "${APPKEY}" "DisplayIcon" "$INSTDIR\LauncherForAll.exe"
  WriteRegStr HKCU "${APPKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${APPKEY}" "UninstallString" '"$INSTDIR\Uninstall-LFA.exe"'
  WriteRegDWORD HKCU "${APPKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${APPKEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetRegView 64
  !insertmacro CheckBinaries
  ReadRegStr $0 HKCU "${APPKEY}" "InstallLocation"
  ${If} $0 == "$INSTDIR"
    DeleteRegKey HKCU "${APPKEY}"
    Delete "$SMPROGRAMS\LauncherForAll.lnk"
    Delete "$DESKTOP\LauncherForAll.lnk"
  ${EndIf}
  Delete "$INSTDIR\LauncherForAll.exe"
  Delete "$INSTDIR\LauncherForAll.exe.config"
  Delete "$INSTDIR\Microsoft.Web.WebView2.Core.dll"
  Delete "$INSTDIR\Microsoft.Web.WebView2.WinForms.dll"
  Delete "$INSTDIR\WebView2Loader.dll"
  Delete "$INSTDIR\LFA-Licenses\WebView2.txt"
  Delete "$INSTDIR\LFA-Licenses\WebView2-Notice.txt"
  Delete "$INSTDIR\LFA-Licenses\Lucide.txt"
  Delete "$INSTDIR\LFA-Licenses\Dashboard-icons.txt"
  Delete "$INSTDIR\LFA-Licenses\UniGetUI.txt"
  Delete "$INSTDIR\LFA-Licenses\IconSources.txt"
  Delete "$INSTDIR\LFA-Licenses\README.md"
  RMDir "$INSTDIR\LFA-Licenses"
  Delete "$INSTDIR\Uninstall-LFA.exe"
  RMDir "$INSTDIR"
SectionEnd



