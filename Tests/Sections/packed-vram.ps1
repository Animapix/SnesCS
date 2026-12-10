# Test section 'packed-vram'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
# Kept out of Resources so that later tests do not embed it.
Copy-Item "$tests/Graphics/packed-vram.bin" .
$packedBytes = [IO.File]::ReadAllBytes("$project/packed-vram.bin") -join ','
[IO.File]::WriteAllText("$project/packed-vram.lua", "local expected = {$packedBytes}`n" + [IO.File]::ReadAllText("$tests/Graphics/packed-vram.lua"))
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/PackedVram.cs.txt"))
$log = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE) { $log; throw 'Packed VRAM build failed' }
if (-not ($log -match 'packed-vram\.bin: 1124 raw bytes, \d+ packed bytes')) { $log; throw 'Packed VRAM size report missing' }
Test-Rom 'packed-vram.lua'
[IO.File]::WriteAllText("$project/Game.cs", "using SuperNes;`nstatic class Game { static void Main() { string file = `"packed-vram.bin`"; Video.LoadPackedVram(file, 0x1000); } }")
$log = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if (!$LASTEXITCODE -or -not ($log -match 'Video\.LoadPackedVram needs its file name written in the call')) { $log; throw 'Expected the packed VRAM path diagnostic' }
Remove-Item -LiteralPath packed-vram.bin, packed-vram.lua
Write-Host 'Packed VRAM: compressed, raw and partial blocks, block ranges and PNG tiles verified in VRAM.'
