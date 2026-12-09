# Shows where a SnesCS game spends its CPU time while it plays by itself.
# Builds the game folder, runs Bench/profile.lua in Mesen (about 3 minutes for a large game),
# then groups the cycles by method or native routine with obj/.../snes-code.json.
# The SDK wait routine (frame) is the idle time until the next refresh.
param(
    [Parameter(Mandatory = $true)][string]$Game,
    [string]$Mesen = $env:MESEN_EXE,
    [int]$Top = 25
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
if (-not $Mesen) { $Mesen = 'C:\Program Files\Mesen\Mesen.exe' }
$folder = (Resolve-Path -LiteralPath $Game).ProviderPath
$log = & dotnet build $folder --nologo -v:q 2>&1
if ($LASTEXITCODE) { $log | Select-String 'error' | Select-Object -First 5 | Out-Host; throw "Build failed: $folder" }
$rom = (Get-ChildItem -LiteralPath $folder -Recurse -Filter *.sfc | Where-Object FullName -like '*\bin\*' | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$codeFile = Get-ChildItem -LiteralPath $folder -Recurse -Filter snes-code.json | Where-Object FullName -like '*\obj\*' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
$budget = Get-Content -LiteralPath (Join-Path $codeFile.DirectoryName 'snes-budget.json') -Raw | ConvertFrom-Json
$code = Get-Content -LiteralPath $codeFile.FullName -Raw | ConvertFrom-Json

# Symbols sorted by address: methods by their C# name, native routines by their label.
$symbols = @($code.methods | Where-Object address -ge 0 | ForEach-Object { [pscustomobject]@{ Address = [int]$_.address; Name = $_.method } }) +
           @($code.natives | ForEach-Object { [pscustomobject]@{ Address = [int]$_.address; Name = "native $($_.label)" } })
$symbols = $symbols | Sort-Object Address
$addresses = [int[]]@($symbols | ForEach-Object { $_.Address })

$out = [IO.Path]::GetTempFileName()
try {
    $p = Start-Process -FilePath $Mesen -ArgumentList "--testRunner --timeout=900 `"$rom`" `"$(Join-Path $here 'profile.lua')`"" -Wait -PassThru -NoNewWindow -RedirectStandardOutput $out
    if ($p.ExitCode -ne 0) { throw "Mesen: code $($p.ExitCode)" }
    $lines = Get-Content -LiteralPath $out
} finally { Remove-Item -LiteralPath $out -ErrorAction SilentlyContinue }

$frames = [int](($lines | Select-String '^frames (\d+)').Matches[0].Groups[1].Value)
$totals = @{}
$all = 0.0
foreach ($line in $lines) {
    if ($line -notmatch '^([0-9a-f]{6}) (\d+)$') { continue }
    $address = [Convert]::ToInt32($Matches[1], 16)
    $cycles = [double]$Matches[2]
    $all += $cycles
    $index = [Array]::BinarySearch($addresses, $address)
    if ($index -lt 0) { $index = (-bnot $index) - 1 }
    # A symbol counts only for its own bank.
    $name = if ($index -ge 0 -and ($addresses[$index] -shr 16) -eq ($address -shr 16)) { $symbols[$index].Name } else { 'other code' }
    $totals[$name] = $totals[$name] + $cycles
}
$clock = if ($budget.region -eq 'PAL') { 21281370.0 } else { 21477272.0 }
$invariant = [Globalization.CultureInfo]::InvariantCulture
"$frames frames, $([math]::Round($all / $frames / $clock * 1000, 2).ToString($invariant)) ms per frame in total (game, SDK and waiting)."
$totals.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First $Top | ForEach-Object {
    [pscustomobject]@{
        'Method or routine' = $_.Key
        'ms per frame' = ($_.Value / $frames / $clock * 1000).ToString('0.000', $invariant)
        'Share' = ($_.Value / $all * 100).ToString('0.0', $invariant) + ' %'
    }
} | Format-Table -AutoSize | Out-String -Width 200
