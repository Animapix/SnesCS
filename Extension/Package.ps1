# SPDX-License-Identifier: MPL-2.0
# Builds snescs-<version>.vsix without Node.js or vsce.
# Install it with: code --install-extension snescs-<version>.vsix
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression

$root = $PSScriptRoot
$manifest = Get-Content -Raw "$root\package.json" | ConvertFrom-Json
$output = "$root\snescs-$($manifest.version).vsix"

# The files of the extension: everything except the tests, the editor settings and the packages.
$files = Get-ChildItem -LiteralPath $root -Recurse -File | Where-Object {
    $relative = $_.FullName.Substring($root.Length + 1).Replace('\', '/')
    -not ($relative -like 'test/*' -or $relative -like '.vscode/*' -or $relative -like '*.vsix' -or
          $relative -eq '.vscodeignore' -or $relative -eq 'Package.ps1' -or $relative -eq 'DEVELOPMENT.md')
}

function Escape([string]$text) { [Security.SecurityElement]::Escape($text) }

# The license of the repository goes into the package, as the official vsce tool does.
$license = Join-Path (Split-Path $root) 'LICENSE'
if (-not (Test-Path $license)) { throw "No LICENSE file at $license" }
if (-not $manifest.icon) { throw 'package.json has no icon' }
$repository = $manifest.repository.url

$vsixManifest = @"
<?xml version="1.0" encoding="utf-8"?>
<PackageManifest Version="2.0.0" xmlns="http://schemas.microsoft.com/developer/vsx-schema/2011" xmlns:d="http://schemas.microsoft.com/developer/vsx-schema-design/2011">
  <Metadata>
    <Identity Language="en-US" Id="$($manifest.name)" Version="$($manifest.version)" Publisher="$($manifest.publisher)" />
    <DisplayName>$(Escape $manifest.displayName)</DisplayName>
    <Description xml:space="preserve">$(Escape $manifest.description)</Description>
    <Tags>$(($manifest.keywords | ForEach-Object { Escape $_ }) -join ',')</Tags>
    <Categories>$($manifest.categories -join ',')</Categories>
    <GalleryFlags>Public</GalleryFlags>
    <License>extension/LICENSE.txt</License>
    <Icon>extension/$($manifest.icon)</Icon>
    <Properties>
      <Property Id="Microsoft.VisualStudio.Code.Engine" Value="$($manifest.engines.vscode)" />
      <Property Id="Microsoft.VisualStudio.Code.ExtensionDependencies" Value="" />
      <Property Id="Microsoft.VisualStudio.Code.ExtensionPack" Value="" />
      <Property Id="Microsoft.VisualStudio.Code.ExtensionKind" Value="workspace" />
      <Property Id="Microsoft.VisualStudio.Code.ExecutesCode" Value="true" />
      <Property Id="Microsoft.VisualStudio.Services.Links.Source" Value="$repository" />
      <Property Id="Microsoft.VisualStudio.Services.Links.Getstarted" Value="$repository" />
      <Property Id="Microsoft.VisualStudio.Services.Links.GitHub" Value="$repository" />
      <Property Id="Microsoft.VisualStudio.Services.Links.Support" Value="$($manifest.bugs.url)" />
      <Property Id="Microsoft.VisualStudio.Services.Links.Learn" Value="$(Escape $manifest.homepage)" />
      <Property Id="Microsoft.VisualStudio.Services.Branding.Color" Value="$($manifest.galleryBanner.color)" />
      <Property Id="Microsoft.VisualStudio.Services.Branding.Theme" Value="$($manifest.galleryBanner.theme)" />
      <Property Id="Microsoft.VisualStudio.Services.GitHubFlavoredMarkdown" Value="true" />
      <Property Id="Microsoft.VisualStudio.Services.Content.Pricing" Value="Free" />
    </Properties>
  </Metadata>
  <Installation>
    <InstallationTarget Id="Microsoft.VisualStudio.Code" />
  </Installation>
  <Dependencies />
  <Assets>
    <Asset Type="Microsoft.VisualStudio.Code.Manifest" Path="extension/package.json" Addressable="true" />
    <Asset Type="Microsoft.VisualStudio.Services.Content.Details" Path="extension/README.md" Addressable="true" />
    <Asset Type="Microsoft.VisualStudio.Services.Content.License" Path="extension/LICENSE.txt" Addressable="true" />
    <Asset Type="Microsoft.VisualStudio.Services.Content.Changelog" Path="extension/CHANGELOG.md" Addressable="true" />
    <Asset Type="Microsoft.VisualStudio.Services.Icons.Default" Path="extension/$($manifest.icon)" Addressable="true" />
  </Assets>
</PackageManifest>
"@

$types = @{ '.vsixmanifest' = 'text/xml'; '.json' = 'application/json'; '.js' = 'application/javascript';
            '.md' = 'text/markdown'; '.svg' = 'image/svg+xml'; '.png' = 'image/png'; '.txt' = 'text/plain'; '.html' = 'text/html' }
$extensions = @('.vsixmanifest', '.txt') + @($files | ForEach-Object { $_.Extension.ToLowerInvariant() }) | Sort-Object -Unique
foreach ($extension in $extensions) {
    if (-not $types.ContainsKey($extension)) { throw "No content type for $extension files" }
}
$contentTypes = '<?xml version="1.0" encoding="utf-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">' +
    (($extensions | ForEach-Object { "<Default Extension=`"$_`" ContentType=`"$($types[$_])`" />" }) -join '') + '</Types>'

if (Test-Path $output) { Remove-Item $output }
$stream = [IO.File]::Open($output, 'CreateNew')
$zip = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create)
function Add-Text([string]$name, [string]$text) {
    $writer = New-Object IO.StreamWriter($zip.CreateEntry($name).Open(), (New-Object Text.UTF8Encoding($false)))
    $writer.Write($text)
    $writer.Dispose()
}
try {
    Add-Text '[Content_Types].xml' $contentTypes
    Add-Text 'extension.vsixmanifest' $vsixManifest
    Add-Text 'extension/LICENSE.txt' ([IO.File]::ReadAllText($license))
    foreach ($file in $files) {
        # Entry names use forward slashes, whatever the system.
        $name = 'extension/' + $file.FullName.Substring($root.Length + 1).Replace('\', '/')
        $entry = $zip.CreateEntry($name)
        $target = $entry.Open()
        $source = [IO.File]::OpenRead($file.FullName)
        $source.CopyTo($target)
        $source.Dispose()
        $target.Dispose()
    }
}
finally {
    $zip.Dispose()
    $stream.Dispose()
}
"$output ($($files.Count + 1) files)"
