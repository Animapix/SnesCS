# Test section 'fixed-list'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\Compiler\FixedList.cs.txt"))
Copy-Item "$tests\Shared\success-marker.lua" success-marker.lua
Build-Rom
Test-Rom 'success-marker.lua'
# An index equal to Count stops the game: right after a call that lowered Count, then on a list of int.
$fault = [IO.File]::ReadAllText("$tests\Compiler\FixedListFault.cs.txt")
Copy-Item "$tests\Shared\fault-marker.lua" fault-marker.lua
foreach ($access in 'shots[k].X += 1;', 'var ids = new FixedList<int>(2); ids.Add(1); int beyond = ids[ids.Count];') {
    [IO.File]::WriteAllText("$project\Game.cs", $fault.Replace('shots[k].X += 1; // fault', $access))
    Build-Rom
    Test-Rom 'fault-marker.lua'
}
# List<T> is refused with a pointer to FixedList<T>.
[IO.File]::WriteAllText("$project\Game.cs", "using System.Collections.Generic;`nclass Game`n{`n    static void Main() { var items = new List<int>(); items.Add(1); }`n}`n")
$diagnostic = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE -eq 0 -or ($diagnostic -join ' ') -notmatch 'error SNES012: Type not available on the Super NES: List<int>\. Use FixedList<int>') {
    throw "Expected diagnostic SNES012 with FixedList<int>.`n$($diagnostic -join "`n")"
}
Write-Host 'FixedList: lists of structs, objects, int, bool and byte, Add, RemoveAt, RemoveAtSwapBack, Clear, ref elements and index checks verified.'
