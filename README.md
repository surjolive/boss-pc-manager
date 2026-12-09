<p align="center">
	<a href="https://github.com/surjolive/boss-pc-manager">
		<img src="Assets/BOSS%20PC%20Manager.png" width="440" alt="BOSS PC MANAGER logo">
	</a>
</p>

<h1 align="center"><a href="https://github.com/surjolive/boss-pc-manager">BOSS PC MANAGER</a></h1>

<p align="center"><strong>Your PC. Your Power. Your Control.</strong><br>Windows PC monitoring and maintenance tools by SURJO LIVE.</p>

<p align="center">
	<a href="https://github.com/surjolive/boss-pc-manager/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/surjolive/boss-pc-manager?display_name=tag&logo=github"></a>
	<a href="https://github.com/surjolive/boss-pc-manager/stargazers"><img alt="GitHub stars" src="https://img.shields.io/github/stars/surjolive/boss-pc-manager?style=flat&logo=github"></a>
	<a href="https://github.com/surjolive/boss-pc-manager/forks"><img alt="GitHub forks" src="https://img.shields.io/github/forks/surjolive/boss-pc-manager?style=flat&logo=github"></a>
	<a href="https://github.com/surjolive/boss-pc-manager/issues"><img alt="Open issues" src="https://img.shields.io/github/issues/surjolive/boss-pc-manager?style=flat&logo=github"></a>
	<a href="https://github.com/surjolive/boss-pc-manager/commits/main"><img alt="Last commit" src="https://img.shields.io/github/last-commit/surjolive/boss-pc-manager?style=flat&logo=github"></a>
</p>

<p align="center">
	<a href="https://www.microsoft.com/windows/windows-11">Windows 10/11</a> |
	<a href="https://dotnet.microsoft.com/download/dotnet/10.0">.NET 10</a> |
	<a href="https://learn.microsoft.com/dotnet/desktop/wpf/">WPF</a> |
	C# / MVVM
</p>

<p align="center">
	<a href="#features">Features</a> |
	<a href="#tray-workflow">Tray workflow</a> |
	<a href="#download-and-build">Build</a> |
	<a href="ROADMAP.md">Roadmap</a> |
	<a href="CONTRIBUTING.md">Contribute</a> |
	<a href="SUPPORT.md">Support</a> |
	<a href="https://github.com/surjolive/boss-pc-manager/issues/new/choose">Report an issue</a>
</p>

BOSS PC MANAGER is a Windows 10/11 x64 PC manager, system monitor, and maintenance utility built with C#, .NET 10, and WPF. It provides live hardware readings, a tray-first workflow, a preview-based PC cleaner, process and startup tools, network diagnostics, and reversible performance controls.

**Powered by SURJO LIVE.** Hardware sensor values depend on driver and device support. This utility complements Windows; it does not replace Windows Security or antivirus software.

## What is BPM?

**BPM means BOSS PC MANAGER**: a Windows PC management companion built to make everyday system information and maintenance actions easier to reach. Instead of requiring the full dashboard to stay open, BPM lives in the system tray and offers a compact view of live CPU, memory, graphics, and drive readings, with quick access to cleaning, process inspection, and a reversible performance profile.

BPM brings common Windows PC manager tools together in one native C# and WPF application. It reads system data from Windows and supported hardware sensors, and routes repairs and uninstall tasks through Windows' own utilities. The goal is practical control: show what an operation will affect, ask before making changes, and keep a way back where the operation supports restoration.

The cleaner previews eligible temporary and cache files before removal. Performance controls save the active Windows power plan before switching. Security status is informational; Windows Defender, Windows Firewall, and Windows Security remain in charge. BPM does not invent sensor readings, silently remove files, disable security services, or claim to replace Windows protection.

## Features

- **System monitor:** CPU load, RAM, system-drive use, uptime, Windows version, network throughput, and supported CPU/GPU/motherboard/storage sensors.
- **System tray:** Starts with a compact live panel. Scan junk, inspect processes, and apply a performance profile without opening the full manager.
- **PC cleaner:** Scans allowlisted temporary, thumbnail, crash-dump, and browser-cache paths. Review the complete file list, select entries, then confirm removal.
- **Process manager:** Shows sampled CPU and working-set memory, supports filtering, and requests confirmation before stopping eligible current-session processes.
- **Startup manager:** Lists current-user Run entries, confirms changes, and keeps a restore backup.
- **Performance profile:** Saves and restores the current Windows power plan. It does not stop security services or background processes.
- **Storage tools:** Read-only large-file, duplicate-file, and empty-folder scans in a selected folder.
- **Network tools:** Ping, adapter/IP information, a user-started Cloudflare speed test, and a confirmed DNS-cache flush.
- **System report:** Exports measured system and adapter details to a JSON file chosen by the user, after warning that computer, hardware, and local IP information may be included. Reports are not uploaded.
- **Windows and security tools:** Windows shortcuts, confirmed SFC/DISM launchers, and Defender/Firewall status read from Windows.
- **Desktop preferences:** Dark/light themes, local settings, and diagnostic logging.

## Tray workflow

The app starts in the notification area with a compact panel, not the full dashboard. The panel has **Overview**, **Cleaner**, **Processes**, and **Boost** sections. Right-click the tray icon for **Scan junk (preview)**, **Performance profile**, **Show processes**, **Open full PC Manager**, or **Exit**. Closing or minimizing the full manager returns it to the tray.

Cleaner scans show activity and a file-by-file preview. Checked files are marked for removal; deletion is confirmation-gated. Scanning alone never deletes files.

## Screenshots

![BOSS PC MANAGER dashboard on Windows](Screenshots/pc-manager-dashboard.png)

The app normally starts in the tray. To open the full manager directly for a demo or screenshot, launch `BossPcManager.exe --show-manager`.

## Releases and platform support

| Platform | Release package | Status |
| --- | --- | --- |
| Windows 10/11 x64 | [Download the standalone installer](https://github.com/surjolive/boss-pc-manager/releases/latest/download/BossPcManager-Setup-1.0.0-win-x64.exe) | Supported |
| Linux x64 | None | Not supported: the app uses WPF and Windows APIs |
| macOS | None | Not supported: the app uses WPF and Windows APIs |

See [all releases](https://github.com/surjolive/boss-pc-manager/releases). Linux and macOS packages require a cross-platform UI and platform-specific services; this project does not publish pretend or untested builds for those systems.

## Download and build

Requirements: Windows, the .NET 10 SDK, and Inno Setup 6.

Build the self-contained Windows x64 installer from PowerShell:

```powershell
./build-installer.ps1
```

The script publishes the app to `publish/win-x64` and creates `artifacts/BossPcManager-Setup-1.0.0-win-x64.exe`. The per-user installer includes Start Menu and optional desktop shortcuts plus an uninstaller. A .NET Desktop Runtime is not required on the target PC.

For a compile-only check:

```powershell
dotnet build .\BossPcManager.csproj
```

## Safety and limitations

- The application runs as the signed-in user and does not request administrator rights at startup. SFC/DISM launch separately after confirmation and Windows UAC approval.
- Cleaner deletion is restricted to scanned allowlisted paths. Storage analysis is read-only. Registry edits are limited to confirmed current-user startup actions with backup/restore.
- Unsupported hardware sensors report unavailable instead of simulated values.
- Windows Update cleanup, Recycle Bin emptying, automatic app startup configuration, notifications, automatic update checks, storage-category analysis, and pausing background apps are not implemented. The gaming profile changes only the Windows power plan.
- There is no composite health score because the app has no reliable, consistent Windows health metric to base one on.
- No automated test suite is included yet. The release script validates publishing and installer compilation; manual tray and Windows integration checks are also needed.

## Brand assets

See [Assets/README.md](Assets/README.md) for the supplied logo, compact mark, and Windows icon roles.

## Contributing and support

- Looking for a useful first task? See the [roadmap](ROADMAP.md) and starter ideas in [CONTRIBUTING.md](CONTRIBUTING.md).
- Read [CONTRIBUTING.md](CONTRIBUTING.md) before opening a pull request.
- Use [SUPPORT.md](SUPPORT.md) for troubleshooting and issue reports.
- Report security concerns privately as described in [SECURITY.md](SECURITY.md).

## Hardware monitoring dependency

LibreHardwareMonitorLib provides supported hardware sensor readings. See the [upstream project and license](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor).