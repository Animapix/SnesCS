# Measures UniformActiveArea.SetActiveArea in Mesen PAL. 1 ms of PAL time is 21 281 master cycles.
# The game (Jump/Game.cs) registers 41 fixed objects of 16 x 16 pixels in clusters and moves a window of
# 256 x 224 pixels: a jump from X=616 to X=755 at Y=82 and back, steps of 1 to 4 pixels, a diagonal scroll and
# jumps between windows that do not overlap. Then 400 random queries with moved, removed and edge objects, and
# jumps over a line of 256 objects that cross k objects per vertical edge of the window.
# Every query is checked against a brute-force test of all objects: visible IDs, exited IDs, no duplicates.
# For each case, the script gives the average, the 95th percentile and the maximum of SetActiveArea alone, then
# of the reading of the visible and exited IDs that follows it, in microseconds.
# With -Reference, the same game is also built with the SDK and compiler of another checkout of the repository,
# and both are shown side by side. Example:
#   Bench\UniformActiveArea\UniformActiveArea.ps1 -Reference C:\Work\SnesCS-0.5.4
# With -Game Grid, the game is Grid/Game.cs: fixed objects on a grid of 16 pixels and walkers registered by columns
# of 32 pixels. The 'exact' build uses exact areas and rounds the positions itself, as games did before grid mode,
# with the SDK of -Reference if given; the 'grid' build defines GRID and uses grid mode. Both give the same IDs.
# With -Reference, 'grid ref' is the grid build with the SDK of the reference.
param(
    [string]$Mesen = $env:MESEN_EXE,
    [string]$Reference = '',
    [ValidateSet('Jump', 'Grid')][string]$Game = 'Jump'
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
if (-not $Mesen) { $Mesen = 'C:\Program Files\Mesen\Mesen.exe' }
$Mesen = (Resolve-Path -LiteralPath $Mesen).ProviderPath
$clock = 21281370.0
$invariant = [Globalization.CultureInfo]::InvariantCulture

# Builds a copy of the game with the SDK of the given checkout and returns the lines printed by uniform.lua.
function Measure-Checkout($root, [string[]]$options = @()) {
    $work = Join-Path ([IO.Path]::GetTempPath()) ("uniform-bench-" + [guid]::NewGuid().ToString('n'))
    try {
        Copy-Item -LiteralPath (Join-Path $here $Game) -Destination $work -Recurse
        Remove-Item -LiteralPath (Join-Path $work 'bin'), (Join-Path $work 'obj') -Recurse -Force -ErrorAction SilentlyContinue
        $targets = Join-Path $root 'SDK\SnesCS.targets'
        $log = & dotnet build $work --nologo -v:q "-p:LocalSdkTargets=$targets" @options 2>&1
        if ($LASTEXITCODE) { $log | Select-String 'error' | Select-Object -First 5 | Out-Host; throw "Build failed with $root" }
        $rom = Get-ChildItem -LiteralPath (Join-Path $work 'bin') -Recurse -Filter *.sfc | Select-Object -First 1
        $out = Join-Path $work 'mesen.txt'
        $p = Start-Process -FilePath $Mesen -ArgumentList "--testRunner --timeout=120 `"$($rom.FullName)`" `"$(Join-Path $here 'uniform.lua')`"" -Wait -PassThru -NoNewWindow -RedirectStandardOutput $out
        $lines = Get-Content -LiteralPath $out
        if ($p.ExitCode -ne 0) { throw "Mesen: code $($p.ExitCode) with $root $($lines | Select-Object -First 3)" }
        $result = $lines | Where-Object { $_ -match '^R ' } | Select-Object -First 1
        if (-not $result) { throw "The bench did not finish with $root." }
        $r = $result.Split(' ')
        if ([int]$r[2] -ne 0) { throw "With $root, $($r[2]) of $($r[1]) checked queries failed: first at query $($r[3]), code $($r[4])." }
        "  {0}: {1} queries checked, no failure" -f $root, $r[1] | Out-Host
        $lines | Where-Object { $_ -match '^T ' }
    } finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}

# "T <scenario> <query> <read> <k>" lines: cycles of SetActiveArea and of the reading of the IDs.
function Group-Times($lines) {
    $groups = [ordered]@{}
    foreach ($line in $lines) {
        $w = $line.Split(' ')
        $key = if ($w[1] -eq '17') { 'line' + $w[4].PadLeft(2, '0') } else { $w[1] }
        if (-not $groups.Contains($key)) { $groups[$key] = [Collections.Generic.List[object]]::new() }
        $groups[$key].Add(@([double]$w[2], [double]$w[3]))
    }
    $groups
}

# Average, 95th percentile (nearest rank) and maximum, in microseconds.
function Get-Stats([double[]]$cycles) {
    $sorted = $cycles | Sort-Object
    $average = ($sorted | Measure-Object -Average).Average
    $p95 = $sorted[[math]::Ceiling($sorted.Count * 0.95) - 1]
    @($average, $p95, $sorted[-1]) | ForEach-Object { $_ / $clock * 1e6 }
}

$names = [ordered]@{
    '3' = 'Jump X=616 -> 755'; '5' = 'Jump X=755 -> 616'; '7' = 'Steps of 1-4 px'; '9' = 'Diagonal 2+1 px'
    '11' = 'Disjoint windows'; '13' = 'Random checks'
}
$current = (Resolve-Path -LiteralPath (Join-Path $here '..\..')).ProviderPath
$runs = [ordered]@{}
if ($Game -eq 'Grid') {
    $names = [ordered]@{
        '21' = 'Fixed, steps 1-4 px X'; '23' = 'Fixed, steps 1-4 px Y'; '25' = 'Fixed, diagonal 2+1'
        '27' = 'Fixed, on grid lines'; '29' = 'Fixed, jumps overlap'; '31' = 'Fixed, disjoint jumps'
        '33' = 'Fixed, camera still'; '41' = 'Walkers, steps 1-4 px'; '43' = 'Walkers, diagonal'
        '45' = 'Walkers, jumps overlap'; '47' = 'Walkers, disjoint'; '49' = 'Walkers, camera still'
        '51' = 'Columns, steps 1-4 px'; '53' = 'Columns, diagonal'; '55' = 'Columns, camera still'
    }
    $exactRoot = if ($Reference) { (Resolve-Path -LiteralPath $Reference).ProviderPath } else { $current }
    $runs['exact'] = Group-Times (Measure-Checkout $exactRoot)
    if ($Reference) { $runs['grid ref'] = Group-Times (Measure-Checkout $exactRoot @('-p:DefineConstants=GRID')) }
    $runs['grid'] = Group-Times (Measure-Checkout $current @('-p:DefineConstants=GRID'))
} else {
    if ($Reference) { $runs['before'] = Group-Times (Measure-Checkout (Resolve-Path -LiteralPath $Reference).ProviderPath) }
    $runs['after'] = Group-Times (Measure-Checkout $current)
}
$keys = @($names.Keys) + @(@($runs.Values)[-1].Keys | Where-Object { $_ -like 'line*' })

''
'{0,-26} {1,-8} {2,-29} {3}' -f '', '', 'SetActiveArea (us)', 'Reading of the IDs (us)'
'{0,-26} {1,-8} {2,7} {3,7} {4,7}   {5,7} {6,7} {7,7}' -f 'Case', 'Build', 'avg', 'p95', 'max', 'avg', 'p95', 'max'
foreach ($key in $keys) {
    $name = if ($names.Contains($key)) { $names[$key] } else { "Line, $([int]$key.Substring(4)) per edge" }
    foreach ($run in $runs.Keys) {
        $samples = $runs[$run][$key]
        if (-not $samples) { continue }
        $query = Get-Stats ($samples | ForEach-Object { $_[0] })
        $total = Get-Stats ($samples | ForEach-Object { $_[1] })
        $cells = ($query + $total) | ForEach-Object { $_.ToString('0', $invariant) }
        '{0,-26} {1,-8} {2,7} {3,7} {4,7}   {5,7} {6,7} {7,7}' -f $name, $run, $cells[0], $cells[1], $cells[2], $cells[3], $cells[4], $cells[5]
        $name = ''
    }
}
