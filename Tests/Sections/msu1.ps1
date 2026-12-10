# Test section 'msu1'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Hardware/Msu1.cs.txt"))
Build-Rom
$msuLua = [IO.File]::ReadAllText("$tests/Hardware/msu1.lua")
& "$tests/Hardware/Msu1Files.ps1" -Folder "$project/bin/Debug/net10.0" -Name SnesGame
[IO.File]::WriteAllText("$project/msu1.lua", $msuLua.Replace('local present = PRESENT', 'local present = true'))
Test-Rom 'msu1.lua'
Remove-Item -LiteralPath "$project/bin/Debug/net10.0/SnesGame.msu", "$project/bin/Debug/net10.0/SnesGame-1.pcm", "$project/bin/Debug/net10.0/SnesGame-3.pcm"
[IO.File]::WriteAllText("$project/msu1.lua", $msuLua.Replace('local present = PRESENT', 'local present = false'))
Test-Rom 'msu1.lua'
