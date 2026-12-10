# Test section 'structs'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\Compiler\Structs.cs.txt"))
Copy-Item "$tests\Shared\success-marker.lua" success-marker.lua
Build-Rom
Test-Rom 'success-marker.lua'
# A two-dimensional array of structs is refused where it is created.
[IO.File]::WriteAllText("$project\Game.cs", "struct Spot { public int X; }`nclass Game`n{`n    static void Main() { var spots = new Spot[2, 2]; spots[0, 0].X = 1; }`n}`n")
$diagnostic = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE -eq 0 -or ($diagnostic -join ' ') -notmatch 'Game\.cs\(4,\d+\): error SNES012: Two-dimensional array of structs not available on the Super NES: Spot\[,\]') {
    throw "Expected diagnostic SNES012 on line 4 of Game.cs.`n$($diagnostic -join "`n")"
}
Write-Host 'Structs: copies, parameters, results, static and object fields, nested structs, struct arrays, methods, operators and refusal of 2D struct arrays verified.'
