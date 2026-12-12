# Test section 'gameplay'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/Camera2D.cs.txt"))
Copy-Item "$tests/Gameplay/camera2d.lua" .
Build-Rom
Test-Rom 'camera2d.lua'
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\Gameplay\ActiveArea.cs.txt"))
Build-Rom
Test-Rom 'success-marker.lua'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/UniformActiveArea.cs.txt"))
Build-Rom
# 750 random steps compared with ActiveArea take about 300 frames.
[IO.File]::WriteAllText("$project/uniform-area.lua", [IO.File]::ReadAllText("$project/success-marker.lua").Replace('frames > 120', 'frames > 900'))
Test-Rom 'uniform-area.lua'
# Multi-bank code calls methods with JSL: the native subroutines inside SetActiveArea must keep JSR and RTS.
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank UniformActiveArea build failed' }
Test-Rom 'uniform-area.lua'
Remove-Item -LiteralPath uniform-area.lua
# Grid mode: fixed objects on a grid of 16 pixels and walkers registered by columns of 32 pixels, through scrolls of
# 1 to 4 pixels, diagonals, edges on the grid lines, jumps, removals and column changes with the camera still. Each
# query is compared with a test of every rectangle and with an exact area. In single and multi-bank code.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$root/Bench/UniformActiveArea/Grid/Game.cs"))
Copy-Item "$tests/Gameplay/uniform-grid.lua" .
foreach ($code in '', 'MultiBank') {
    & $dotnet build SnesGame.csproj -p:DefineConstants=GRID "-p:SnesCode=$code" -nodeReuse:false --nologo
    if ($LASTEXITCODE) { throw "Grid UniformActiveArea build failed ($code)" }
    # 3,795 checked queries take longer than the usual timeout when many sections run at once.
    $p = Start-Process -FilePath $Mesen -WorkingDirectory $project -WindowStyle Hidden -Wait -PassThru -ArgumentList '--testRunner --timeout=60 bin/Debug/net10.0/SnesGame.sfc uniform-grid.lua'
    if ($p.ExitCode -ne 0) { throw "Mesen: code $($p.ExitCode) (uniform-grid.lua, $code)" }
}
Remove-Item -LiteralPath uniform-grid.lua
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\Gameplay\GameRandom.cs.txt"))
Build-Rom
Test-Rom 'success-marker.lua'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/IndexPool.cs.txt"))
Build-Rom
Test-Rom 'success-marker.lua'
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\Gameplay\CollisionGroup.cs.txt"))
Build-Rom
Test-Rom 'success-marker.lua'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/CollisionGrid.cs.txt"))
Copy-Item "$tests/Gameplay/CollisionGrid.ldtk" .
Build-Rom
Test-Rom 'success-marker.lua'
# 128 columns put row 256 (bytes) or row 128 (words) in the next LoROM bank.
$pathLayers = foreach ($value in 1, 256) {
    $pathCells = [int[]]::new(128 * 258)
    $boundaryRow = if ($value -eq 1) { 256 } else { 128 }
    $pathCells[$boundaryRow * 128 + 1] = $value
    @{ __identifier = "Cells$value"; __type = 'IntGrid'; __gridSize = 8
       __cWid = 128; __cHei = 258; intGridCsv = $pathCells }
}
$pathMap = @{ levels = @(@{ identifier = 'Room'; layerInstances = $pathLayers }) }
[IO.File]::WriteAllText("$project/BankedPath.ldtk", ($pathMap | ConvertTo-Json -Depth 7 -Compress))
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/SpecializedCollisions.cs.txt"))
Build-Rom
Test-Rom 'success-marker.lua'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/Slopes.cs.txt"))
Build-Rom
Test-Rom 'success-marker.lua'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/Subpixel.cs.txt"))
Build-Rom
Test-Rom 'success-marker.lua'
