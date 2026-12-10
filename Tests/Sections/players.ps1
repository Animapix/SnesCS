# Test section 'players'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
$source = [IO.File]::ReadAllText("$project\Player.cs")
$pattern = 'const int Speed\s*=\s*\d+\s*;'
if ($source -notmatch $pattern) { throw 'Speed constant not found in Player.cs' }
$lua = [IO.File]::ReadAllText("$tests\Gameplay\two-players.lua")
foreach ($speed in 2,4) {
    [IO.File]::WriteAllText("$project\Player.cs", ($source -replace $pattern,"const int Speed = $speed;"))
    [IO.File]::WriteAllText("$project\test.lua", "local speed = $speed" + [Environment]::NewLine + $lua)
    Build-Rom
    Test-Rom 'test.lua'
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes("$project\bin\Debug\net10.0\SnesGame.sfc"))).Replace("-","") }
    finally { $sha.Dispose() }
    if ($speed -eq 2) { $original = $hash }
    elseif ($hash -eq $original) { throw 'Same ROM after changing the speed' }
    Write-Host "Speed $speed verified in Mesen. SHA-256 $hash"
}
