param([string]$ProjectFile)
$ErrorActionPreference = 'Stop'
$fixture = Get-Content "$PSScriptRoot/Composition.json" -Raw | ConvertFrom-Json
$layers = $fixture.levels[0].layerInstances
$ochre = ($layers | Where-Object __identifier -eq Ochre).gridTiles[0]
$blue = ($layers | Where-Object __identifier -eq Blue).gridTiles[0]
$ochre.px = @(40,24)
$blue.f = 1
foreach ($case in @(
    @{ Bg = 1; X = 40; Error = '16 visible opaque colors after composition; maximum 15 per 8x8 cell.' },
    @{ Bg = 2; X = 48; Error = 'this cell brings the group to 30 opaque colors; maximum 15 across this BG2 group.' },
    @{ Bg = 3; X = 40; Error = '16 visible opaque colors after composition; maximum 3 per 8x8 cell.' }
)) {
    $blue.px = @($case.X,24)
    $bg = "BG$($case.Bg)"
    $key = "PaletteCheck.ldtk#Test/${bg}:Ochre,Blue"
    [IO.File]::WriteAllText((Join-Path $PWD 'PaletteCheck.ldtk'), ($fixture | ConvertTo-Json -Depth 40 -Compress))
    [IO.File]::WriteAllText((Join-Path $PWD 'Game.cs'), "using SuperNes; static class Game { static void Main() { new LdtkBackground(`"$key`").Draw(); } }")
    $output = & dotnet build $ProjectFile --nologo
    $expected = "${key}: $bg cell ($($case.X / 8),3), level pixel ($($case.X),24): $($case.Error)"
    if ($LASTEXITCODE -eq 0 -or !(($output -join "`n").Contains("error SNES001: $expected"))) {
        throw "Expected diagnostic: $expected`n$output"
    }
}
