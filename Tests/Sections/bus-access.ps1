# Test section 'bus-access'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Hardware/BusAccess.cs.txt"))
Copy-Item "$tests/Hardware/bus-access.lua" .
Build-Rom
Test-Rom 'bus-access.lua'
