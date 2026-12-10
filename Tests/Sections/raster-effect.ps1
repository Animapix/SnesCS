# Test section 'raster-effect'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/RasterEffect.cs.txt"))
Copy-Item "$tests/Graphics/raster-effect.lua" .
Build-Rom
Test-Rom 'raster-effect.lua'
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank raster effect build failed' }
Test-Rom 'raster-effect.lua'
Write-Host 'Raster effects: gradient, scroll bands, waves, disc and band windows, custom table and channels verified line by line, single and multi-bank.'
