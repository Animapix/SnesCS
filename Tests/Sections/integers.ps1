# Test section 'integers'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\Compiler\Integers.cs.txt"))
Copy-Item "$tests\Compiler\integers.lua" integers.lua
Build-Rom
Test-Rom 'integers.lua'
& $dotnet build SnesGame.csproj -p:SnesCartridge=LoROM-FastROM -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'FastROM build failed' }
$fastRom = [IO.File]::ReadAllBytes("$project\bin\Debug\net10.0\SnesGame.sfc")
if ($fastRom[0x7fd5] -ne 0x30) { throw 'Expected a FastROM LoROM header' }
Test-Rom 'integers.lua'
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\Compiler\RamArrays.cs.txt"))
Copy-Item "$tests\Compiler\ram-arrays.lua" ram-arrays.lua
Build-Rom
Test-Rom 'ram-arrays.lua'
Write-Host '32-bit integers, division, arrays, static fields, virtual calls and allocations verified.'
