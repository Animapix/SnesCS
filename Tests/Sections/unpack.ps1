# Test section 'unpack'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
# Kept out of Resources so that later tests do not embed them.
Copy-Item "$tests/Graphics/unpack.bin", "$tests/Graphics/unpack-one.bin" .
$unpackBytes = [IO.File]::ReadAllBytes("$project/unpack.bin") -join ','
[IO.File]::WriteAllText("$project/unpack.lua", "local expected = {$unpackBytes}`n" + [IO.File]::ReadAllText("$tests/Graphics/unpack.lua"))
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/Unpack.cs.txt"))
$log = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE) { $log; throw 'Unpack build failed' }
if (-not ($log -match 'unpack\.bin: 28549 raw bytes, \d+ packed bytes')) { $log; throw 'Unpack size report missing' }
Test-Rom 'unpack.lua'
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank unpack build failed' }
Test-Rom 'unpack.lua'
# A raw filler moves the first compressed chunk to the end of a bank and the next ones to the following bank.
[IO.File]::WriteAllBytes("$project/Resources/unpack-filler.bin", [byte[]]::new(26000))
& $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Unpack bank boundary build failed' }
Test-Rom 'unpack.lua'
Remove-Item -LiteralPath Resources/unpack-filler.bin
[IO.File]::WriteAllText("$project/Game.cs", "using SuperNes;`nstatic class Game { static void Main() { string file = `"unpack.bin`"; Packed.Unpack(file, new byte[4]); } }")
$log = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if (!$LASTEXITCODE -or -not ($log -match 'Packed\.Unpack needs its file name written in the call')) { $log; throw 'Expected the unpack path diagnostic' }
Remove-Item -LiteralPath unpack.bin, unpack-one.bin, unpack.lua
Write-Host 'Packed files: 28,549 bytes and PNG tiles expanded into WRAM identical to the source, single and multi-bank, across a bank boundary.'
