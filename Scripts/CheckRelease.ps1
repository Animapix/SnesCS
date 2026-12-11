# SPDX-License-Identifier: MPL-2.0
# Checks the version of the NuGet packages SnesCS and SnesCS.Templates.
#   -Base <ref>   For a pull request: fails when the packaged files change while their
#                 version is already on NuGet, so a release is never forgotten.
#   -Publish      Before publishing: fails when the version is already on NuGet, has no
#                 CHANGELOG section or already has its tag. Writes the release notes to
#                 -NotesFile and the version to the GitHub step output.
param(
    [string]$Base,
    [switch]$Publish,
    [string]$NotesFile = 'release-notes.md'
)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

# Every place that names the SDK version must agree.
$places = [ordered]@{
    'NuGet/SnesCS.csproj' = '<Version>([^<]+)</Version>'
    'Templates/SnesCS.Templates.csproj' = '<Version>([^<]+)</Version>'
    'Templates/Game/SnesGame.csproj' = 'Include="SnesCS"\s+Version="([^"]+)"'
}
foreach ($example in Get-ChildItem Examples -Filter *.csproj -Recurse) {
    $relative = $example.FullName.Substring((Get-Location).Path.Length + 1).Replace('\', '/')
    if ((Get-Content $example.FullName -Raw) -match 'Include="SnesCS"') { $places[$relative] = 'Include="SnesCS"\s+Version="([^"]+)"' }
}
$versions = [ordered]@{}
foreach ($file in $places.Keys) {
    $match = [regex]::Match((Get-Content $file -Raw), $places[$file])
    if (-not $match.Success) { throw "No SnesCS version found in $file." }
    $versions[$file] = $match.Groups[1].Value
}
$version = $versions['NuGet/SnesCS.csproj']
$different = $versions.Keys | Where-Object { $versions[$_] -ne $version }
if ($different) {
    $list = ($versions.Keys | ForEach-Object { "  $_ : $($versions[$_])" }) -join "`n"
    throw "The SnesCS version is not the same everywhere:`n$list"
}
Write-Host "SnesCS version: $version"

function Test-Published([string]$id) {
    try {
        $index = Invoke-RestMethod "https://api.nuget.org/v3-flatcontainer/$($id.ToLowerInvariant())/index.json"
        return $index.versions -contains $version.ToLowerInvariant()
    } catch {
        # A package never published answers 404.
        if ($_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 404) { return $false }
        throw
    }
}
$published = @('SnesCS', 'SnesCS.Templates') | Where-Object { Test-Published $_ }

if ($Base) {
    # The files that go into one of the two packages.
    $packaged = '^(Compiler|SDK|NuGet|Native|Templates|Tools/Mesen|Tools/Asar)/|^LICENSE$'
    $changed = @(git diff --name-only "$Base...HEAD" | Where-Object { $_ -match $packaged })
    if ($LASTEXITCODE) { throw "git diff against $Base failed." }
    if (-not $changed) {
        Write-Host 'The packages do not change: nothing to publish.'
    } elseif ($published) {
        $shown = ($changed | Select-Object -First 10) -join "`n  "
        Write-Host "::error::The NuGet packages change, but SnesCS $version is already on NuGet. Prepare a new version (version number in the .csproj files and a CHANGELOG section) before merging."
        throw "Packaged files changed since $version was published:`n  $shown"
    } else {
        Write-Host "::notice::After the merge, the Publish to NuGet button will publish SnesCS $version."
    }
}

if ($Publish) {
    if ($published) { throw "$($published -join ' and ') $version is already on NuGet. Prepare a new version first." }
    $changelog = Get-Content CHANGELOG.md -Raw
    $section = [regex]::Match($changelog, "(?ms)^## $([regex]::Escape($version))\s*\r?\n(.*?)(?=^## |\z)")
    if (-not $section.Success) { throw "CHANGELOG.md has no '## $version' section." }
    $tag = "v$version"
    if (git ls-remote --tags origin "refs/tags/$tag") { throw "The tag $tag already exists." }
    $notes = $section.Groups[1].Value.Trim() + "`n`nPackages: [SnesCS](https://www.nuget.org/packages/SnesCS/$version), [SnesCS.Templates](https://www.nuget.org/packages/SnesCS.Templates/$version)`n"
    Set-Content -Path $NotesFile -Value $notes -Encoding utf8
    if ($env:GITHUB_OUTPUT) { "version=$version" | Add-Content $env:GITHUB_OUTPUT }
    Write-Host "Ready to publish SnesCS $version."
}
