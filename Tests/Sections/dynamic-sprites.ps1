# Test section 'dynamic-sprites'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/DynamicSprite.cs.txt"))
Copy-Item "$tests/Graphics/dynamic-sprite.lua","$tests/Graphics/dynamic-frames.png" .
Build-Rom
Test-Rom 'dynamic-sprite.lua'
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank dynamic sprite build failed' }
Test-Rom 'dynamic-sprite.lua'
Remove-Item -LiteralPath dynamic-sprite.lua, dynamic-frames.png
Write-Host 'Dynamic sprites: frames, copies, mirrored drawing and full queue verified in VRAM and OAM, single and multi-bank.'
