# Test section 'animation-transition'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $tests, $root, $dotnet, $Mesen and the helper functions are already set.
# AnimationTransition: scripted poses of a door that opens, closes, turns back from the pose on screen and retreats
# faster on an event; then 200 frames where 16 transitions show the same poses as the same logic written by hand.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/AnimationTransition.cs.txt"))
Copy-Item "$tests/Graphics/animation-transition.lua" .
Build-Rom
Test-Rom 'animation-transition.lua'
Remove-Item -LiteralPath animation-transition.lua
