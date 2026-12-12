# Test section 'platform-queries'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $tests, $root, $dotnet, $Mesen and the helper functions are already set.
# CollisionGrid.FindFloor, MoveDown, DropThroughTop and MoveUp: a hitbox lands exactly on floors and one-way platforms,
# drops through one platform onto the next, cannot drop through a solid floor, and slips past ceiling corners within the
# tolerance unless a wall blocks the shift. The game written with MoveY, MoveYOneWay and MoveX by hand must reach the same
# positions on every frame, in single and multi-bank code.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/PlatformQueries.cs.txt"))
Copy-Item "$tests/Gameplay/platform-queries.lua" .

function Get-PlatformResult($what) {
    $out = Join-Path $project 'platform-queries.txt'
    $p = Start-Process -FilePath $Mesen -WorkingDirectory $project -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput $out `
        -ArgumentList '--testRunner --timeout=40 bin/Debug/net10.0/SnesGame.sfc platform-queries.lua'
    $lines = @(Get-Content -LiteralPath $out)
    Remove-Item -LiteralPath $out
    $result = $lines | Where-Object { $_ -match '^R ' } | Select-Object -Last 1
    if ($p.ExitCode -ne 0 -or -not $result) { throw "Platform queries ($what): code $($p.ExitCode) $result $($lines | Select-Object -Last 2)" }
    $result
}
$results = foreach ($variant in @(@('queries', '', ''), @('queries multi-bank', '', 'MultiBank'), @('by hand', 'BEFORE', ''))) {
    # Only the properties a variant sets: an empty global property would also rebuild the compiler.
    $properties = @()
    if ($variant[1]) { $properties += "-p:DefineConstants=$($variant[1])" }
    if ($variant[2]) { $properties += "-p:SnesCode=$($variant[2])" }
    $output = & $dotnet build SnesGame.csproj @properties -nodeReuse:false --nologo 2>&1 | Out-String
    if ($LASTEXITCODE) { throw "Platform queries ($($variant[0])) build failed:`n$(($output -split "`n" | Where-Object { $_ -match 'error' } | Select-Object -First 5) -join "`n")" }
    Get-PlatformResult $variant[0]
}
if (@($results | Select-Object -Unique).Count -ne 1) { throw "Platform queries differ from the code by hand: $($results -join ' / ')" }
Remove-Item -LiteralPath platform-queries.lua
