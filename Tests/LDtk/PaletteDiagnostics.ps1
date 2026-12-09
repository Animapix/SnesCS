param([string]$ProjectFile)
$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 drops "__type" while reading JSON (a .NET Framework type hint),
# and LDtk uses it for the layer kind. Rename it while editing, then restore it on save.
$typeAlias = '"snescs_layer_type"'
$fixture = (Get-Content "$PSScriptRoot/Composition.json" -Raw).Replace('"__type"', $typeAlias) | ConvertFrom-Json
function Save-Fixture {
    $json = ($fixture | ConvertTo-Json -Depth 40 -Compress).Replace($typeAlias, '"__type"')
    [IO.File]::WriteAllText((Join-Path $PWD 'PaletteCheck.ldtk'), $json)
}
$layers = $fixture.levels[0].layerInstances
$ochre = ($layers | Where-Object __identifier -eq Ochre).gridTiles[0]
$blue = ($layers | Where-Object __identifier -eq Blue).gridTiles[0]
$ochre.px = @(40,24)
$blue.f = 1
# Direct PNG import reports the original asset, source pixel and 8x8 tile.
Copy-Item "$PSScriptRoot/../Graphics/PaletteOverflow.png" .
[IO.File]::WriteAllText((Join-Path $PWD 'Game.cs'), 'using SuperNes; static class Game { static void Main() { Graphics.LoadImage("PaletteOverflow.png"); } }')
$output = & dotnet build $ProjectFile --nologo
if ($LASTEXITCODE -eq 0 -or !(($output -join "`n").Contains('PaletteOverflow.png: Pixel (15,0), 8x8 tile (1,0): this pixel introduces the 16th opaque SNES color; maximum 15 across the image.'))) {
    throw "Expected a PNG palette diagnostic at source pixel (15,0).`n$output"
}

foreach ($case in @(
    @{ Bg = 1; X = 40; Error = '16 visible opaque colors after composition; maximum 15 per 8x8 cell. Visible layers: Blue (Resources/PaletteBlue.png), Ochre (Resources/PaletteOchre.png).' },
    @{ Bg = 2; X = 48; Error = 'this cell brings the group to 30 opaque colors; maximum 15 across this BG2 group.' },
    @{ Bg = 3; X = 40; Error = '16 visible opaque colors after composition; maximum 3 per 8x8 cell.' }
)) {
    $blue.px = @($case.X,24)
    $bg = "BG$($case.Bg)"
    $selection = if ($case.Bg -eq 1) { "Ochre,Blue,Plants" } else { "Ochre,Blue" }
    $key = "PaletteCheck.ldtk#Test/${bg}:$selection"
    Save-Fixture
    [IO.File]::WriteAllText((Join-Path $PWD 'Game.cs'), "using SuperNes; static class Game { static void Main() { new LdtkBackground(`"$key`").Draw(); } }")
    $output = & dotnet build $ProjectFile --nologo
    $expected = "${key}: $bg cell ($($case.X / 8),3), level pixel ($($case.X),24): $($case.Error)"
    if ($LASTEXITCODE -eq 0 -or !(($output -join "`n").Contains("error SNES001: $expected"))) {
        throw "Expected diagnostic: $expected`n$output"
    }
}

# Keep the same tiles, cell and BG. Removing the flip leaves exactly 15 visible colors.
$blue.f = 0
$blue.px = @(40,24)
Save-Fixture
[IO.File]::WriteAllText((Join-Path $PWD 'Game.cs'), 'using SuperNes; static class Game { static void Main() { new LdtkBackground("PaletteCheck.ldtk#Test/BG1:Ochre,Blue,Plants").Draw(); } }')
& dotnet build $ProjectFile --nologo
if ($LASTEXITCODE) { throw 'Corrected 15-color BG1 cell failed to compile.' }
