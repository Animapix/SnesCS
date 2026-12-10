# Test section 'ownership'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/Ownership.cs.txt"))
Copy-Item "$tests/Graphics/ownership.lua" .
Build-Rom
Test-Rom 'ownership.lua'
# The same ROM built for diagnostics must stop at the first overlap.
& $dotnet build SnesGame.csproj -p:SnesDiagnostics=true -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Diagnostic ownership build failed' }
Test-Rom 'ownership.lua'
Write-Host 'Ownership: game HDMA next to an SDK effect and the transfer queue, overlaps of channels, sprite slots and video memory reported, safety stop in a diagnostic build.'
