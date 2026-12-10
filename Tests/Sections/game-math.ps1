# Test section 'game-math'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/GameMath.cs.txt"))
Copy-Item "$tests/Gameplay/game-math.lua" .
Build-Rom
Test-Rom 'game-math.lua'
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank game math build failed' }
Test-Rom 'game-math.lua'
Write-Host 'GameMath: angle, distance, square root and speeds compared with exact references in 256 directions, at four scales and at the bounds, single and multi-bank.'
