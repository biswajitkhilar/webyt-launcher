# WebYT Launcher

A Windows desktop app for installing and updating WebYT software. HopeCUT Pro is the first product in the catalog.

[Download the latest Windows x64 installer](https://github.com/biswajitkhilar/webyt-launcher/releases/latest)

## Getting started

1. Install the .NET 8 Desktop Runtime for Windows x64 if needed.
2. Close any portable copy, run the signed MSI and open **WebYT Launcher** from Start.
3. Choose **Updates → Check for updates**. The launcher and HopeCUT Pro have separate GitHub release feeds. No GitHub login is required.

Personal builds use the self-signed WebYT HopeCUT Pro Release Signing certificate. Windows must trust the matching certificate for signature verification. These packages are intended for the owner's configured PC. Public availability does not confer public certificate trust.

## Updates

**Update and restart** appears when the installed launcher has a newer stable release. The launcher downloads a signed MSI and checks its size, SHA-256 digest, Windows Authenticode status, pinned publisher certificate, MSI family and version. A temporary copy of the signed launcher waits for the original process to close, verifies the package again, starts Windows Installer and reopens the installed app. The updater blocks ambiguous installations and downgrades. Launcher restarts require a user action.

The app catalog supports search, release notes, installation, repair and removal. Automatic updates for managed apps are off by default. When enabled, they run at startup and every four hours while the launcher is open, skipping open or excluded products. Settings are stored separately in %LOCALAPPDATA%\WebYT\Launcher. Downloads can be paused during a session. A server timeout may require a fresh download.

## Development

Use the .NET 8 SDK on Windows x64. The launcher artwork was created for WebYT. The HopeCUT Pro icon belongs to Biswajit.

~~~powershell
dotnet build -c Debug
dotnet './bin/Debug/net8.0-windows/WebYT Launcher.dll' --preview obj/views
dotnet './bin/Debug/net8.0-windows/WebYT Launcher.dll' --verify-release obj/check.log
~~~

The preview renders the UI and tests upgrade eligibility. The release check downloads the current packages, checks cancellation and resume, verifies signatures and rejects altered metadata. Neither test runs setup. The release check requires Windows trust for the actual signing certificate.

## Maintainer release process

The Windows workflow builds the source and runs checks. Release signing stays on the maintainer's machine. It requires PowerShell 7.3+, WiX 5, the Windows SDK signing tools, GitHub CLI and the matching code-signing identity in the current user's certificate store. No key material belongs in the repository.

- Bump the three-part version in WebYT.Launcher.csproj and add packaging/notes-X.Y.Z.md.
- Commit and push to main. Check the Windows workflow.
- Run **pwsh -File packaging/release.ps1** from the clean checkout to build, sign, timestamp, verify and publish. The script creates a draft and compares the uploaded digest before making the release public. For a local build only, run **pwsh -File packaging/build.ps1**.

Use stable tags vX.Y.Z with a webyt-launcher-X.Y.Z-windows-x64.msi asset. Keep the MSI upgrade and component IDs stable. New products belong in catalog.json. Signer changes require a reviewed transition build.
