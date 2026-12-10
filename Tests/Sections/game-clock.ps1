# Test section 'game-clock'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/GameClock.cs.txt"))
Copy-Item "$tests/Gameplay/game-clock.lua" .
foreach ($region in 'NTSC', 'PAL') {
    & $dotnet build SnesGame.csproj -p:SnesRegion=$region -nodeReuse:false --nologo
    if ($LASTEXITCODE) { throw "GameClock $region build failed" }
    Test-Rom 'game-clock.lua'
}
Write-Host 'GameClock: 3 seconds last 180 logic steps in PAL and NTSC, missed frame caught up once, speeds converted for 50 Hz.'
