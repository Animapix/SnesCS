# Test section 'resources'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
& "$tests/Compiler/ResourceSize.ps1" SnesGame.csproj
