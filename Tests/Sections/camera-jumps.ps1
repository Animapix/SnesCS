# Test section 'camera-jumps'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $tests, $root, $dotnet, $Mesen and the helper functions are already set.
# LdtkBackground.SetCamera over a level of 128 x 80 cells whose cell (c, r) shows tile (5c + 7r) % 61: slow scrolls,
# overlapping and disjoint jumps, windows that cross the 32-row wrap of VRAM by one or two rows from either side, a
# return to the start, a jump during a fade and one while the game keeps forced blank. Every picture is checked against
# the level; no VRAM DMA may run while the display is on outside vertical blank. Then the jumps again with the game
# busy in vertical blank: the reload runs past it, under forced blank, and the display comes back at the next frame.
# PAL and NTSC, and the CameraJumps example.
Copy-Item "$tests/LDtk/camera-tiles.png" Resources
Copy-Item "$tests/LDtk/camera-jumps.lua" .
$cells = [Text.StringBuilder]::new()
for ($r = 0; $r -lt 80; $r++) {
    for ($c = 0; $c -lt 128; $c++) {
        $t = (5 * $c + 7 * $r) % 61
        if ($cells.Length) { [void]$cells.Append(",`n") }
        [void]$cells.Append("{`"px`":[$($c * 8),$($r * 8)],`"src`":[$(($t % 8) * 8),$([math]::Floor($t / 8) * 8)],`"f`":0,`"t`":$t,`"a`":1}")
    }
}
$level = '{"defs":{"tilesets":[{"uid":1,"relPath":"camera-tiles.png","pxWid":64,"pxHei":64,"tileGridSize":8,"padding":0,"spacing":0,"enumTags":[]}]},' +
    '"levels":[{"identifier":"World","pxWid":1024,"pxHei":640,"layerInstances":[{"__identifier":"Ground","__type":"Tiles","__gridSize":8,' +
    '"__tilesetDefUid":1,"__cWid":128,"__cHei":80,"__pxTotalOffsetX":0,"__pxTotalOffsetY":0,"gridTiles":[' + $cells + '],"autoLayerTiles":[]}]}]}'
[IO.File]::WriteAllText("$project/Resources/camera.ldtk", $level)
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/LDtk/CameraJumps.cs.txt"))

function Test-CameraJumps($region) {
    & $dotnet build SnesGame.csproj "-p:SnesRegion=$region" -nodeReuse:false --nologo
    if ($LASTEXITCODE) { throw "Camera jumps ($region) build failed" }
    $out = Join-Path $project 'camera-jumps.txt'
    $p = Start-Process -FilePath $Mesen -WorkingDirectory $project -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput $out `
        -ArgumentList '--testRunner --timeout=30 bin/Debug/net10.0/SnesGame.sfc camera-jumps.lua'
    $lines = @(Get-Content -LiteralPath $out)
    Remove-Item -LiteralPath $out
    if ($p.ExitCode -ne 0) { throw "Camera jumps ($region): Mesen code $($p.ExitCode) $($lines | Select-Object -Last 2)" }
    $summary = ($lines | Where-Object { $_ -match '^S ' }).Split(' ')
    if ([int]$summary[3] -ne 0) { throw "Camera jumps ($region): $($summary[3]) frames missed" }
    # Without the busy vertical blank, PAL pictures go blank only while the game keeps forced blank (frames 242-245).
    $blank = @($lines | Where-Object { $_ -match '^P (\d+) \d+ \d+ 1 ' -and [int]$Matches[1] -lt 250 } | ForEach-Object { [int]$_.Split(' ')[1] })
    if ($region -eq 'PAL' -and ($blank -join ',') -ne '242,243,244,245') { throw "Camera jumps (PAL): blank pictures $($blank -join ',')" }
    "Camera jumps ($region): $($summary[1]) pictures, $($summary[2]) in forced blank, no frame missed." | Write-Host
}
Test-CameraJumps 'PAL'
Test-CameraJumps 'NTSC'
Remove-Item -LiteralPath camera-jumps.lua, Resources/camera.ldtk, Resources/camera-tiles.png
Write-Host 'Camera jumps: every picture matches the level after scrolls, jumps and wraps, in PAL and NTSC, with no VRAM DMA outside vertical blank.'
