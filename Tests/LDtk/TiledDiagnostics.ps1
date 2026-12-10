param([string]$ProjectFile)
$ErrorActionPreference = 'Stop'
# Each Tiled feature outside the imported subset must stop the build with its own reason.
function Expect-Refusal([string]$Key, [string]$Message) {
    [IO.File]::WriteAllText((Join-Path $PWD 'Game.cs'), "using SuperNes; static class Game { static void Main() { new TiledLayer(`"$Key`").Draw(); } }")
    $output = & dotnet build $ProjectFile --nologo
    if ($LASTEXITCODE -eq 0 -or !(($output -join "`n").Contains("${Key}: $Message"))) {
        throw "Expected the Tiled diagnostic: ${Key}: $Message`n$output"
    }
}
function Save-Map($Edit) {
    $map = Get-Content "$PSScriptRoot/TiledCompare.tmj" -Raw | ConvertFrom-Json
    & $Edit $map
    [IO.File]::WriteAllText((Join-Path $PWD 'TiledCheck.tmj'), ($map | ConvertTo-Json -Depth 20 -Compress))
}

Expect-Refusal 'TiledCheck.tmx#Ground' 'Tiled XML maps (.tmx) are not imported. Save the map as JSON (.tmj) in Tiled.'
Save-Map { param($m) $m.infinite = $true }
Expect-Refusal 'TiledCheck.tmj#Ground' 'Infinite Tiled maps are not imported. Uncheck Infinite in the map properties.'
Save-Map { param($m) $m.orientation = 'isometric' }
Expect-Refusal 'TiledCheck.tmj#Ground' "Only orthogonal Tiled maps are imported, not 'isometric'."
Save-Map { param($m) $m.layers[0].data[1] = [uint32]5 + [uint32]0x20000000 }
Expect-Refusal 'TiledCheck.tmj#Ground' 'Rotated tile at (16, 0). The Super NES flips tiles but cannot rotate them.'
Save-Map { param($m) $m.layers[0].data[2] = 2 }
Expect-Refusal 'TiledCheck.tmj#Ground' 'Tile at (32, 0) comes from another tileset. Use one tileset per layer.'
Save-Map { param($m) $m.tilesets[1] = [pscustomobject]@{ firstgid = 5; source = 'sparse.tsj' } }
Expect-Refusal 'TiledCheck.tmj#Ground' 'External tilesets (.tsj, .tsx) are not imported. Embed the tileset in the map.'
Save-Map { param($m) $m.layers[1] | Add-Member compression 'zlib' }
Expect-Refusal 'TiledCheck.tmj#GroundBase64' 'Compressed tile layer data (zlib) is not imported. Choose CSV or uncompressed Base64.'
Save-Map { param($m) $m.layers[0].type = 'objectgroup' }
Expect-Refusal 'TiledCheck.tmj#Ground' 'Expected a tile layer.'
Remove-Item -LiteralPath TiledCheck.tmj
Write-Host 'Tiled: .tmx, infinite, isometric, rotated tile, mixed tilesets, external tileset, compressed data and object layer refused.'
