# Test section 'labels'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Debugger/MesenLabels.cs.txt"))
# Add's parameters may share their addresses with other frames: take their labels from the file.
function Test-Labels($properties) {
    & $dotnet build SnesGame.csproj @properties -nodeReuse:false --nologo
    if ($LASTEXITCODE) { throw "Debugger labels build failed: $properties" }
    $mlb = Get-Content 'bin/Debug/net10.0/SnesGame.mlb'
    $lua = [IO.File]::ReadAllText("$tests/Debugger/mesen-labels.lua")
    foreach ($name in 'amount','bonus','total') {
        $line = $mlb | Where-Object { $f = $_.Split(':', 4); $f.Count -eq 4 -and ($f[3] -split '\\n') -contains "Game.Add.$name" } | Select-Object -First 1
        if (-not $line) { throw "No debugger label for Game.Add.$name" }
        $lua = $lua.Replace("`"$($name.ToUpperInvariant())`"", "`"$($line.Split(':')[2])`"")
    }
    [IO.File]::WriteAllText("$project/mesen-labels.lua", $lua)
    Test-Rom 'mesen-labels.lua'
}
Test-Labels @()
Test-Labels @('-p:SnesCode=MultiBank')
Test-Labels @('-p:SnesCartridge=HiROM', '-p:SnesCode=MultiBank')
Remove-Item -LiteralPath mesen-labels.lua
Write-Host 'Debugger labels: Mesen loads SnesGame.mlb, stops at a method by name and reads parameters and static fields by name, LoROM, multi-bank and HiROM.'
