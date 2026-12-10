# Test section 'mode7'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
Copy-Item "$tests/Graphics/mode7-board.bin" Resources
Copy-Item "$tests/Graphics/mode7-camera.lua" .
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/Mode7Camera.cs.txt"))
foreach ($region in 'PAL','NTSC') {
    & $dotnet build SnesGame.csproj -p:SnesRegion=$region -nodeReuse:false --nologo
    if ($LASTEXITCODE) { throw "Mode 7 camera build failed ($region)" }
    Test-Rom 'mode7-camera.lua'
}
Copy-Item "$tests/Graphics/mode7-perspective.lua" .
# WriteAllText gives Game.cs a new timestamp, so MSBuild recompiles instead of reusing the camera test.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/Mode7Perspective.cs.txt"))
foreach ($region in 'PAL','NTSC') {
    & $dotnet build SnesGame.csproj -p:SnesRegion=$region -nodeReuse:false --nologo
    if ($LASTEXITCODE) { throw "Mode 7 perspective build failed ($region)" }
    Test-Rom 'mode7-perspective.lua'
}
Remove-Item -LiteralPath Resources/mode7-board.bin
