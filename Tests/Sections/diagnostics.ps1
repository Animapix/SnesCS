# Test section 'diagnostics'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project\Game.cs", 'class Game { static void Main() => System.Console.WriteLine("PC"); }')
$diagnostic = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE -eq 0 -or ($diagnostic -join ' ') -notmatch 'Game.Main, IL_[0-9A-F]+') {
    throw 'Expected an IL diagnostic for the program outside the profile.'
}
if (($diagnostic -join ' ') -notmatch 'Game\.cs\(1,\d+\): error SNES010: \.NET function not available on the Super NES: Console\.WriteLine') {
    throw "Expected diagnostic SNES010 on line 1 of Game.cs.`n$($diagnostic -join "`n")"
}
if (($diagnostic -join ' ') -match 'error SNES001') {
    throw 'The located diagnostic must not be repeated as SNES001.'
}
# A refused local type is reported where the local is used, not at the call in Main.
[IO.File]::WriteAllText("$project\Game.cs", "class Game`n{`n    static int x;`n    static void Main() { Move(); }`n    static void Move() { float speed = 1.5f; x = (int)speed; }`n}`n")
$diagnostic = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE -eq 0 -or ($diagnostic -join ' ') -notmatch 'Game\.cs\(5,\d+\): error SNES011: Type not available on the Super NES: float \(Game\.Move') {
    throw "Expected diagnostic SNES011 on line 5 of Game.cs.`n$($diagnostic -join "`n")"
}
Write-Host 'Instruction outside the profile refused at its C# line, with its error code, method and IL position.'
