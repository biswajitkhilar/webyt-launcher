#Requires -Version 7.3
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $repo='biswajitkhilar/webyt-launcher'
    $version=([xml](Get-Content WebYT.Launcher.csproj -Raw)).Project.PropertyGroup.Version
    $tag="v$version"
    $notes="packaging/notes-$version.md"
    if (!(Test-Path $notes -PathType Leaf)) {throw "Add $notes before publishing."}
    $head=git rev-parse HEAD
    $main=gh api "repos/$repo/commits/main" --jq .sha
    if ($head -ne $main -or (git status --porcelain)) {throw 'Publish from a clean checkout of the current GitHub main branch.'}
    & "$PSScriptRoot/build.ps1"
    $name="webyt-launcher-$version-windows-x64.msi"
    $file="dist/$version/$name"
    $sums="dist/$version/SHA256SUMS.txt"
    $expected=(Get-FileHash $file).Hash
    gh release create $tag $file $sums --repo $repo --target $head --draft --title "WebYT Launcher $version" --notes-file $notes
    $rid=gh release view $tag --repo $repo --json apiUrl --jq .apiUrl
    $assets=gh api $rid | ConvertFrom-Json
    $msi=$assets.assets | Where-Object name -eq $name
    if ($msi.digest -ne "sha256:$expected") {throw 'Uploaded hash mismatch. Review the draft.'}
    gh release edit $tag --repo $repo --draft=false --latest
} finally {
    Pop-Location
}
