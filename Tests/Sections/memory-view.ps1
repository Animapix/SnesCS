# Test section 'memory-view'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
Copy-Item "$tests/Storage/memory-view.bin" Resources/
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Storage/MemoryView.cs.txt"))
Build-Rom
Test-Rom 'success-marker.lua'
Remove-Item -LiteralPath Resources/memory-view.bin
