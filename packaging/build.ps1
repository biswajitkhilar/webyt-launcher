#Requires -Version 7.2
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$PSNativeCommandUseErrorActionPreference = $true
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $version = ([xml](Get-Content WebYT.Launcher.csproj -Raw)).Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a three-part launcher version.' }
    $thumbprint = 'C43EE730566DAF81164BFCAE6D866065073696CD'
    $pin = 'AA52871F99D4D0DA10C5031198446EB14B2FD04E2E3B46762991419E29FA2381'
    $cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$thumbprint"
    if (!$cert.HasPrivateKey -or $cert.GetCertHashString('SHA256') -ne $pin) { throw 'The WebYT signing identity is unavailable.' }
    $tool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (!$tool) { throw 'Install the Windows SDK signing tools.' }
    function Set-WebYTSignature([string]$File) {
        & $tool sign /s My /sha1 $thumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $File
        if ($LASTEXITCODE) {throw "Signing failed for $File"}
        & $tool verify /pa /tw $File
        if ($LASTEXITCODE) {throw "Signature verification failed for $File"}
        $sig=Get-AuthenticodeSignature -LiteralPath $File
        if ($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or $sig.SignerCertificate.GetCertHashString('SHA256') -ne $pin) {
            throw "Unexpected signing identity or missing timestamp for $File"
        }
    }
    $staging = (New-Item -ItemType Directory -Path (Join-Path 'obj' ("package-"+[guid]::NewGuid().ToString('N')))).FullName
    $out = (New-Item -ItemType Directory -Path "dist/$version" -Force).FullName
    dotnet publish WebYT.Launcher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:UseSharedCompilation=false -o $staging
    if ($LASTEXITCODE) {throw 'Publish failed.'}
    $exe = Join-Path $staging 'WebYT Launcher.exe'
    Set-WebYTSignature $exe
    $name="webyt-launcher-$version-windows-x64.msi"
    $msi=Join-Path $staging $name
    wix build packaging/Launcher.wxs -arch x64 -d "Version=$version" -d "LauncherExe=$exe" -o $msi
    if ($LASTEXITCODE) {throw 'WiX packaging failed.'}
    # Check property normalization in an isolated session. Do not run the install sequence.
    $installer=New-Object -ComObject WindowsInstaller.Installer
    $installer.UILevel=2
    $session=$installer.OpenPackage($msi,1)
    try {
        foreach ($scope in '1','2','MSIINSTALLPERUSER=1') {
            $session.Property('ALLUSERS')=$scope
            if ($session.DoAction('WebYTPerUser') -ne 1 -or $session.Property('ALLUSERS') -ne '') {
                throw 'The launcher did not normalize legacy update arguments to per-user scope.'
            }
        }
    } finally {
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($session)
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($installer)
    }
    Set-WebYTSignature $msi
    $extract=Join-Path $staging 'extracted'
    wix msi decompile $msi -x $extract -o (Join-Path $staging 'check.wxs')
    if ($LASTEXITCODE) {throw 'Could not inspect the installer.'}
    $hash=(Get-FileHash -LiteralPath $exe).Hash
    $match=Get-ChildItem $extract -File -Recurse | Where-Object { (Get-FileHash $_.FullName).Hash -eq $hash }
    if (!$match) {throw 'The MSI does not contain the signed launcher.'}
    Copy-Item -LiteralPath $msi -Destination $out
    $digest=(Get-FileHash -LiteralPath $msi).Hash.ToLowerInvariant()
    "$digest *$name" | Set-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Encoding ascii
    Write-Output "Verified installer at $out\$name"
} finally {
    Pop-Location
}
