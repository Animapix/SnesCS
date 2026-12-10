# Test section 'sprites'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/SpriteLoad.cs.txt"))
$monitor = [IO.File]::ReadAllText("$root/Tools/Mesen/SpriteLoad.lua")
$checks = [IO.File]::ReadAllText("$tests/Graphics/sprite-load.lua")
[IO.File]::WriteAllText("$project/sprite-load.lua", $monitor + [Environment]::NewLine + $checks)
Build-Rom
Test-Rom 'sprite-load.lua'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/VideoScene.cs.txt"))
Copy-Item "$tests/Graphics/video-scene.lua" .
Build-Rom
Test-Rom 'video-scene.lua'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/SpriteTileMemory.cs.txt"))
Build-Rom
Test-Rom 'success-marker.lua'
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\Graphics\SpriteFrames.cs.txt"))
Build-Rom
Test-Rom 'success-marker.lua'
# The multi-bank calling convention pushes a three-byte return address.
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank sprite range build failed' }
Test-Rom 'success-marker.lua'
