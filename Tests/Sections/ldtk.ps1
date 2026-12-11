# Test section 'ldtk'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\LDtk\LdtkFields.cs.txt"))
Copy-Item "$tests\LDtk\LdtkFields.ldtk" Fixture.ldtk
Copy-Item "$tests\LDtk\LdtkTiles.ldtk" Tiles.ldtk
Copy-Item "$tests\LDtk\SparseAtlas.png" Resources
Copy-Item "$tests\LDtk\ldtk-fields.lua" ldtk-fields.lua
Build-Rom
Test-Rom 'ldtk-fields.lua'
Copy-Item "$tests/LDtk/Composition.json" Composition.ldtk
Copy-Item "$tests/LDtk/ComposeBase.png","$tests/LDtk/ComposeTop.png" Resources
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/LDtk/Composition.cs.txt"))
Copy-Item "$tests/LDtk/composition.lua" .
Build-Rom
Test-Rom 'composition.lua'
Copy-Item "$tests/LDtk/PaletteOchre.png","$tests/LDtk/PaletteBlue.png" Resources
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/LDtk/PaletteGroup.cs.txt"))
Copy-Item "$tests/LDtk/palette-group.lua" .
Build-Rom
Test-Rom 'palette-group.lua'
& "$tests/LDtk/PaletteDiagnostics.ps1" SnesGame.csproj
Copy-Item "$tests/LDtk/TiledCompare.ldtk","$tests/LDtk/TiledCompare.tmj","$tests/LDtk/tiled.lua" .
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/LDtk/Tiled.cs.txt"))
Build-Rom
Test-Rom 'tiled.lua'
& "$tests/LDtk/TiledDiagnostics.ps1" SnesGame.csproj

[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\LDtk\WideCells.cs.txt"))
Copy-Item "$tests\LDtk\WideCells.ldtk","$tests\LDtk\wide-cells.lua" .
Copy-Item "$tests\LDtk\WideCells.png" Resources
Build-Rom
Test-Rom 'wide-cells.lua'
# The same level inside Resources, next to a JSON file and notes that are no text map: any file may live there.
$wideCells = [IO.File]::ReadAllText("$tests\LDtk\WideCells.ldtk").Replace('"Resources/WideCells.png"', '"WideCells.png"')
[IO.File]::WriteAllText("$project\Resources\WideCells.ldtk", $wideCells)
[IO.File]::WriteAllText("$project\Resources\notes.json", '{"level":"WideCells"}')
[IO.File]::WriteAllText("$project\Resources\notes.txt", (1..40 | ForEach-Object { "Line $_ of notes that are longer than the 32 characters of a text map." }) -join "`n")
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\LDtk\WideCells.cs.txt").Replace('"WideCells.ldtk#', '"Resources/WideCells.ldtk#'))
Build-Rom
Test-Rom 'wide-cells.lua'
Remove-Item "$project\Resources\WideCells.ldtk","$project\Resources\notes.json","$project\Resources\notes.txt"
Write-Host 'LDtk, JSON and unused text files accepted in Resources.'
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\LDtk\Stream.cs.txt"))
Copy-Item "$tests\LDtk\Stream.ldtk","$tests\LDtk\stream.lua" .
Build-Rom
Test-Rom 'stream.lua'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/EditableTilemap.cs.txt"))
Copy-Item "$tests/Gameplay/editable-tilemap.lua" .
Build-Rom
Test-Rom 'editable-tilemap.lua'
Write-Host 'EditableTilemap: scroll, redraw and independent edits verified in VRAM.'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/LDtk/Map2D.cs.txt"))
foreach ($cellSize in 8,16) {
    & "$tests/LDtk/Map2D.ps1" -Path "$project/Map2D.ldtk" -Size $cellSize
    $probe = [IO.File]::ReadAllText("$tests/LDtk/map-2d.lua").Replace('TILE_SIZE', [string]$cellSize)
    [IO.File]::WriteAllText("$project/map-2d.lua", $probe)
    Build-Rom
    Test-Rom 'map-2d.lua'
}
