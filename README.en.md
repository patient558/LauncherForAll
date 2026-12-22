<p align="center">
  <img src="assets/logo.svg" alt="LauncherForAll logo" width="72" height="72">
  <br><strong>LauncherForAll</strong>
</p>

<p align="center">A Windows app catalog and launcher with source, version, and checksum verification.</p>

<p align="center">
  <img src="https://img.shields.io/github/v/release/patient558/LauncherForAll?color=2563EB&label=version" alt="Latest release">
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-334155" alt="Windows 10 and 11">
  <img src="https://img.shields.io/github/downloads/patient558/LauncherForAll/total?color=64748B&label=downloads" alt="Total downloads">
</p>

<p align="center"><a href="https://github.com/patient558/LauncherForAll/releases/latest/download/LauncherForAll-Setup.exe"><img src="https://img.shields.io/badge/Download%20installer-v1.0.0-2563EB?style=for-the-badge" alt="Download LauncherForAll"></a></p>

[Русская версия](README.md) · English

## Interface

| Light theme | Dark theme |
| --- | --- |
| ![LauncherForAll light theme](design/LFA-light.png) | ![LauncherForAll dark theme](design/LFA-dark.png) |

## About

LauncherForAll (LFA) helps you find, choose, and install popular Windows applications from one window. It combines a curated catalog with WinGet, shows installed apps, and stores favorites locally.

## Features

- Search by name, WinGet ID, or link; categories, filters, sorting, and a compact list.
- Quick start and local favorites with import and export.
- Multi-select, a download queue, progress, and download cancellation.
- Version selection and installed-app detection.
- Built-in cards for NVIDIA, AMD, and Microsoft Office.
- HTTPS, allowed-domain, version, and SHA-256 checks for direct installers. A checksum mismatch blocks execution.
- Confirmation before an installer starts; light, dark, and system themes.

## Requirements

- 64-bit Windows 10 or Windows 11.
- .NET Framework 4.8.
- Microsoft Edge WebView2 Runtime.
- WinGet from Microsoft's App Installer for catalog and package search.
- Internet access for the catalog, metadata, and installer downloads.

LFA does not install these system components automatically. WinGet may request additional permissions for some operations.

## Install and uninstall

1. Download [LauncherForAll-Setup.exe](https://github.com/patient558/LauncherForAll/releases/latest/download/LauncherForAll-Setup.exe).
2. Verify its SHA-256 against `SHA256SUMS.txt` on the release page.
3. Run the setup and choose a writable folder. Windows may ask for permission for a protected folder.
4. Open LFA from the Start menu. The setup's last page can create a desktop shortcut.

Uninstall through Windows Installed Apps or `Uninstall-LFA.exe` in the installation folder. Favorites are stored separately and remain after uninstall. To remove settings and favorites, close LFA and delete `%LOCALAPPDATA%\LauncherForAll\LauncherForAll.json`.

## Build from source

Build on 64-bit Windows with Windows PowerShell, .NET Framework 4.8, and internet access. The scripts download the WebView2 SDK and NSIS to `build/`; each archive is checked against a pinned SHA-256 before extraction.

```powershell
git clone https://github.com/patient558/LauncherForAll.git
cd LauncherForAll
.\build.ps1 -Test
.\build\test\Checks.exe all
.\build\test\Checks.exe vendors
.\build\test\Checks.exe office
.\package.ps1
```

The installer is written to the project root as `LauncherForAll-Setup.exe`. To test install and uninstall, run `.\tests\Installer.ps1` on a clean test machine. Launch the test UI with `.\build\test\LauncherForAll.exe`; it uses and removes a separate temporary profile. Test screenshots and logs are saved under `build/`.

## Sources and SHA-256

For WinGet installers, LFA reads the URL and SHA-256 from the selected version's metadata. Built-in rules validate allowed publisher sites and download sources. Before launch, the file is checked against the supplied checksum; an error, missing checksum, or ambiguous checksum blocks execution.

Versions and hashes for selected built-in cards are pinned in the project catalog. The qBittorrent alternative build is available only when its version and hash are confirmed by the project's website. GitHub links can be opened manually: LFA displays a warning and asks for extra confirmation when the release has no published checksum. This does not mean that LFA has verified the third-party file on the publisher's behalf.

After downloading, verify the installer with:

```powershell
Get-FileHash .\LauncherForAll-Setup.exe -Algorithm SHA256
```

Compare the result with `SHA256SUMS.txt` from the same release. A checksum can detect file corruption or substitution, but does not by itself prove the publisher's identity.

## Privacy

No account or sync is required, and LFA has no built-in telemetry. Settings and favorites are stored locally in `%LOCALAPPDATA%\LauncherForAll\LauncherForAll.json`. For catalog, icon, and installer data, the app contacts WinGet and relevant external services. When online icons are enabled, image requests or application-site domains are sent to DuckDuckGo. This feature can be disabled in settings. WinGet, Windows, and third-party installers may keep their own logs.

## Known limitations

- WinGet package availability and versions depend on configured sources and the WinGet version on the computer.
- Some packages are not offered when LFA cannot find an unambiguous HTTPS source and verifiable SHA-256.
- Catalog sizes are approximate installer sizes; final disk usage depends on selected components.
- Some installers require administrator rights, open their own windows, or download additional components.
- Installed-app matching against the WinGet index can miss portable apps or some editions.
- For arbitrary GitHub files, users must check the repository owner and release contents.
- The installer has no publisher code-signing certificate. Windows SmartScreen may show a warning.

## Third-party components and attribution

The build includes the Microsoft WebView2 SDK/Loader. WebView2 license and notice files are placed in the installed folder. Icon sources are listed in `assets/IconSources.txt`; Dashboard Icons and Lucide licenses are kept in `assets/icons/LICENSE.txt` and `assets/LUCIDE-LICENSE.txt`. Additional UniGetUI attribution is in `assets/UniGetUI.txt`. Third-party names and logos belong to their respective owners.

No license for the LauncherForAll source code is specified in this repository.

---

See [CHANGELOG.md](CHANGELOG.md) for release notes. Report a bug or suggest an improvement in [Issues](https://github.com/patient558/LauncherForAll/issues).
