# Contributing

Thanks for helping improve BOSS PC MANAGER. Contributions should keep the app safe, measurable, and transparent about unsupported hardware.

## Before opening a pull request

1. Open an issue for larger changes so scope and behavior can be discussed first.
2. Keep changes focused and follow the existing C# and WPF patterns.
3. Never add simulated telemetry or claim an operation succeeded unless Windows confirms it.
4. Keep cleanup restricted to explicit allowlisted paths, preview every file, and require confirmation before deletion.
5. Do not elevate the whole application, disable security controls, or add destructive registry/system operations without a clear confirmation and restore path.
6. Update the README and safety notes when feature behavior changes.

## Build and verify

Use Windows with the .NET 10 SDK and Inno Setup 6:

```powershell
dotnet build .\BossPcManager.csproj
./build-installer.ps1
```

For UI changes, verify the tray-first launch, opening and hiding the full manager, both themes, and the affected tray action. Do not test cleanup against personal files; use a dedicated disposable test folder when adding storage-scan coverage. The repository currently has no automated test suite, so describe manual verification in the pull request.

## Pull request details

Include the user-visible behavior, safety implications, verification commands, and screenshots for significant UI changes. Do not include logs containing personal paths, hardware identifiers, or other private information.