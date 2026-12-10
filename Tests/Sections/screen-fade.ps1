# Test section 'screen-fade'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/ScreenFade.cs.txt"))
Copy-Item "$tests/Graphics/screen-fade.lua" .
Build-Rom
Test-Rom 'screen-fade.lua'
