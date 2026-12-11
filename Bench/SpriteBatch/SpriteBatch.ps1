# Measures SpriteBatch in Mesen. 1 ms of PAL time is 21 281 master cycles.
#   Stress      Always run: the SDK test game (Tests/Graphics/SpriteBatch.cs.txt) changes all 20 slots of a
#               batch each frame, ten writes and ten hides, then applies them with a moving camera.
#               Reports the whole call (commands and Apply) and the native routine alone.
#   Trail       With -Reference and -Candidate: two copies of Mushroom Quest, the first one drawing its jump
#               trail with individual sprite calls, the second one with a SpriteBatch (JumpTrail.cs.txt
#               replaces the JumpTrail class of its Player.cs). trail.lua replays
#               long diagonal falls with a moving camera and logs the OAM after every upload. The script
#               then checks that both copies upload the same OAM on every frame, that no upload is missed,
#               and that the batch adds no VRAM write. Times are per frame, on the frames where the trail
#               shows. The cost of the batch is its Draw call plus what its Sample costs more than the
#               reference Sample, so the preparation of the commands is counted.
# The game folders are built in place (bin and obj). Example:
#   Bench\SpriteBatch\SpriteBatch.ps1 -Reference C:\Games\MushroomQuest-calls -Candidate C:\Games\MushroomQuest-batch
param(
    [string]$Mesen = $env:MESEN_EXE,
    [string]$Reference = '',
    [string]$Candidate = ''
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
if (-not $Mesen) { $Mesen = 'C:\Program Files\Mesen\Mesen.exe' }
$Mesen = (Resolve-Path -LiteralPath $Mesen).ProviderPath
$clock = 21281370.0
$invariant = [Globalization.CultureInfo]::InvariantCulture

function Build-Rom($folder) {
    $log = & dotnet build $folder --nologo -v:q 2>&1
    if ($LASTEXITCODE) { $log | Select-String 'error' | Select-Object -First 5 | Out-Host; throw "Build failed: $folder" }
    $rom = Get-ChildItem -LiteralPath $folder -Recurse -Filter *.sfc | Where-Object FullName -like '*\bin\*' |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    $rom.FullName
}

function Run-Mesen($rom, $script) {
    $out = [IO.Path]::GetTempFileName()
    try {
        $p = Start-Process -FilePath $Mesen -ArgumentList "--testRunner --timeout=180 `"$rom`" `"$script`"" -Wait -PassThru -NoNewWindow -RedirectStandardOutput $out
        $lines = Get-Content -LiteralPath $out
        if ($p.ExitCode -ne 0) { throw "Mesen: code $($p.ExitCode) for $rom $($lines | Select-Object -First 3)" }
        $lines
    } finally { Remove-Item -LiteralPath $out -ErrorAction SilentlyContinue }
}

# Average, 95th percentile (nearest rank) and maximum, in microseconds.
function Show-Times($name, [double[]]$cycles) {
    if (-not $cycles.Count) { "{0,-30} no frame" -f $name; return }
    $sorted = $cycles | Sort-Object
    $us = { param($value) ([double]$value / $clock * 1e6).ToString('0', $invariant) }
    $average = ($sorted | Measure-Object -Average).Average
    $p95 = $sorted[[math]::Ceiling($sorted.Count * 0.95) - 1]
    "{0,-30} {1,4} frames   average {2,5} us   p95 {3,5} us   max {4,5} us" -f $name, $sorted.Count, (& $us $average), (& $us $p95), (& $us $sorted[-1])
}

$stress = Run-Mesen (Build-Rom (Join-Path $here 'Stress')) (Join-Path $here 'stress.lua')
$calls = @($stress | Where-Object { $_ -match '^S \d+ \d+ \d+$' } | ForEach-Object { , ($_.Split(' ')[1..3] | ForEach-Object { [double]$_ }) })
if (-not $calls.Count) { $stress | Out-Host; throw 'The stress game reported no call.' }
'Stress: 20 slots changed per frame (10 writes, 10 hides)'
Show-Times '  Batch (commands + Apply)' ($calls | ForEach-Object { $_[0] })
Show-Times '  Native routine' ($calls | ForEach-Object { $_[1] })
Show-Times '  Batch without native' ($calls | ForEach-Object { $_[0] - $_[1] })
Show-Times '  Individual calls' ($calls | ForEach-Object { $_[2] })

if (-not $Reference -or -not $Candidate) { return }

# "F <frame> key value ... oam <hex>" lines of trail.lua.
function Read-Trail($folder) {
    $script = Join-Path $here 'trail.lua'
    foreach ($line in Run-Mesen (Build-Rom $folder) $script) {
        if ($line -notmatch '^F ') { continue }
        $words = $line.Split(' ')
        $row = @{}
        for ($i = 0; $i -lt $words.Count - 1; $i += 2) { $row[$words[$i]] = $words[$i + 1] }
        $row
    }
}
$before = @(Read-Trail $Reference)
$after = @(Read-Trail $Candidate)
if ($before.Count -ne $after.Count -or -not $after.Count) { throw "Trail frames: $($before.Count) and $($after.Count)" }
$oam = 0; $vram = 0; $shown = @()
for ($i = 0; $i -lt $after.Count; $i++) {
    if ($before[$i].oam -ne $after[$i].oam) { $oam++ }
    if ($before[$i].vram -ne $after[$i].vram) { $vram++ }
    if ([int]$after[$i].active -gt 0) { $shown += $i }
}
$missed = @($before + $after | Where-Object { [int]$_.missed -ne 0 }).Count
''
"Trail: $($after.Count) frames compared, $($shown.Count) with the trail on screen"
"  Frames with a different OAM: $oam. Frames with different VRAM writes: $vram. Missed OAM uploads: $missed."
if (-not $after[0].ContainsKey('native')) { throw 'The candidate does not call SpriteBatch.Apply.' }
Show-Times '  Reference Draw' ($shown | ForEach-Object { [double]$before[$_].draw })
Show-Times '  Batch Draw' ($shown | ForEach-Object { [double]$after[$_].draw })
Show-Times '  Native routine' ($shown | ForEach-Object { [double]$after[$_].native })
Show-Times '  Batch Draw without native' ($shown | ForEach-Object { [double]$after[$_].draw - [double]$after[$_].native })
Show-Times '  Batch total with preparation' ($shown | ForEach-Object {
    [double]$after[$_].draw + [math]::Max(0, [double]$after[$_].sample - [double]$before[$_].sample) +
        [math]::Max(0, [double]$after[$_].clear - [double]$before[$_].clear) })
if ($oam -or $vram -or $missed) { throw 'The batch does not upload the same sprites as the reference.' }
