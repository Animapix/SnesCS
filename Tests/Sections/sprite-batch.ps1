# Test section 'sprite-batch'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
# SpriteBatch writes the same OAM bytes as the individual sprite calls, for random and full batches.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/SpriteBatch.cs.txt"))
Copy-Item "$tests/Graphics/sprite-batch.lua" .
Build-Rom
Test-Rom 'sprite-batch.lua'
# The multi-bank calling convention pushes a three-byte return address.
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank sprite batch build failed' }
Test-Rom 'sprite-batch.lua'
Remove-Item -LiteralPath sprite-batch.lua
Write-Host 'Sprite batch: same OAM as SetSprite, CullSprite and HideSprite on 96 passes, all sizes and edges.'
