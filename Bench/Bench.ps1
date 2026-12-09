# Measures the cost of the code the compiler generates, and compares it with Bench/baseline.json.
#   Patterns/   CPU cycles and code bytes of common C# shapes (Bench/patterns.lua).
#   Games       CPU time per frame while the game plays by itself (Bench/frame-load.lua),
#               code bytes and static variable bytes. TheCrossing is always measured;
#               -Game adds other projects, separated by ';'.
# -Save writes the results as the new baseline.
param(
    [string]$Mesen = $env:MESEN_EXE,
    [string]$Game = '',
    [switch]$Save
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$root = Split-Path $here
if (-not $Mesen) { $Mesen = 'C:\Program Files\Mesen\Mesen.exe' }
$Mesen = (Resolve-Path -LiteralPath $Mesen).ProviderPath
$patterns = 'IntLoop', 'ByteArray', 'UshortArray', 'ObjectFields', 'StaticCalls', 'VirtualCalls', 'MultiplyDivide', 'Comparisons', 'Sprites'
$clocks = @{ PAL = 21281370.0; NTSC = 21477272.0 }

function Build-Project($folder) {
    $log = & dotnet build $folder --nologo -v:q 2>&1
    if ($LASTEXITCODE) { $log | Select-String 'error' | Select-Object -First 5 | Out-Host; throw "Build failed: $folder" }
    $budget = Get-ChildItem -LiteralPath $folder -Recurse -Filter snes-budget.json | Where-Object FullName -like '*\obj\*' |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    $rom = Get-ChildItem -LiteralPath $folder -Recurse -Filter *.sfc | Where-Object FullName -like '*\bin\*' |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    [pscustomobject]@{
        Rom = $rom.FullName
        Budget = Get-Content -LiteralPath $budget.FullName -Raw | ConvertFrom-Json
        Methods = (Get-Content -LiteralPath (Join-Path $budget.DirectoryName 'snes-code.json') -Raw | ConvertFrom-Json).methods
    }
}

function Run-Mesen($rom, $script) {
    $out = [IO.Path]::GetTempFileName()
    try {
        $p = Start-Process -FilePath $Mesen -ArgumentList "--testRunner --timeout=120 `"$rom`" `"$script`"" -Wait -PassThru -NoNewWindow -RedirectStandardOutput $out
        $lines = Get-Content -LiteralPath $out
        if ($p.ExitCode -ne 0) { throw "Mesen: code $($p.ExitCode) for $rom $lines" }
        $lines
    } finally { Remove-Item -LiteralPath $out -ErrorAction SilentlyContinue }
}

$results = [ordered]@{}

# Patterns: one run gives every pattern.
$build = Build-Project (Join-Path $here 'Patterns')
$clock = $clocks[$build.Budget.region]
foreach ($line in Run-Mesen $build.Rom (Join-Path $here 'patterns.lua')) {
    if ($line -match '^pattern (\d+) (\d+)$') {
        $name = $patterns[[int]$Matches[1] - 1]
        $results["$name cycles"] = [int]$Matches[2]
        $method = $build.Methods | Where-Object method -eq "Bench.$name"
        if ($method) { $results["$name code bytes"] = [int]$method.code }
    }
}
if ($results.Count -lt $patterns.Count) { throw 'Some patterns did not report a result.' }

# Games.
$games = @(Join-Path $root 'Examples\TheCrossing') + ($Game -split ';' | Where-Object { $_ })
foreach ($folder in $games) {
    $folder = (Resolve-Path -LiteralPath $folder).ProviderPath
    $name = Split-Path $folder -Leaf
    $build = Build-Project $folder
    $clock = $clocks[$build.Budget.region]
    $load = @{}
    foreach ($line in Run-Mesen $build.Rom (Join-Path $here 'frame-load.lua')) {
        if ($line -match '^(\w+) (\d+)$') { $load[$Matches[1]] = [double]$Matches[2] }
    }
    if (-not $load.ContainsKey('average')) { throw "No frame measurement for $name" }
    $results["$name average ms"] = [math]::Round($load.average / $clock * 1000, 2)
    $results["$name worst ms"] = [math]::Round($load.worst / $clock * 1000, 2)
    $results["$name frame ms"] = [math]::Round($load.frame / $clock * 1000, 2)
    $results["$name frames over"] = [int]$load.over
    $results["$name code bytes"] = [int]$build.Budget.rom.parts.code
    $results["$name variable bytes"] = [int]$build.Budget.variables.used
}

# Comparison with the baseline.
$baselineFile = Join-Path $here 'baseline.json'
$baseline = @{}
if (Test-Path -LiteralPath $baselineFile) {
    (Get-Content -LiteralPath $baselineFile -Raw | ConvertFrom-Json).results.PSObject.Properties | ForEach-Object { $baseline[$_.Name] = $_.Value }
}
$rows = foreach ($key in $results.Keys) {
    $now = $results[$key]
    $before = $baseline[$key]
    $change = ''
    $invariant = [Globalization.CultureInfo]::InvariantCulture
    if ($null -ne $before -and $before -ne 0) { $change = ([double](($now - $before) / $before * 100)).ToString('+0.0;-0.0;0.0', $invariant) + ' %' }
    elseif ($null -ne $before) { $change = if ($now -eq $before) { '0.0 %' } else { 'new value' } }
    $show = { param($value) if ($null -eq $value) { '' } else { ([double]$value).ToString('0.##', $invariant) } }
    [pscustomobject]@{ Measure = $key; Baseline = & $show $before; Now = & $show $now; Change = $change }
}
$rows | Format-Table -AutoSize | Out-Host

if ($Save) {
    $commit = (& git -c safe.directory=* -C $root rev-parse --short HEAD 2>$null)
    [ordered]@{ version = 1; commit = $commit; date = (Get-Date -Format 'yyyy-MM-dd'); results = $results } |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $baselineFile -Encoding utf8
    "Baseline saved: $baselineFile"
}
