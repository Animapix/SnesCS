# Test section 'color-math'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/ColorMath.cs.txt"))
Copy-Item "$tests/Graphics/color-math.lua" .
Build-Rom
Test-Rom 'color-math.lua'
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank color math build failed' }
Test-Rom 'color-math.lua'
Write-Host 'Color math and windows: blend, average, tint, masks inside and outside, limited color math and darkening verified on the picture, single and multi-bank.'
