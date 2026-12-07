param([string]$ProjectFile)
$ErrorActionPreference = 'Stop'
# Mutate only the two loop markers in the existing PCM fixture.
$wav = [IO.File]::ReadAllBytes("$PSScriptRoot/envelope-tone.wav")
$chunk = [Text.Encoding]::ASCII.GetString($wav).IndexOf('smpl', [StringComparison]::Ordinal)
if ($chunk -lt 0) { throw 'Missing smpl fixture chunk' }
$path = Join-Path $PWD 'Sounds/loop-check.wav'
[BitConverter]::GetBytes([int]16).CopyTo($wav,$chunk+52)
[BitConverter]::GetBytes([int]19).CopyTo($wav,$chunk+56)
[IO.File]::WriteAllBytes($path,$wav)
[IO.File]::WriteAllText((Join-Path $PWD 'Game.cs'), [IO.File]::ReadAllText("$PSScriptRoot/WavLoop.cs.txt"))
$log = & dotnet build $ProjectFile --nologo
if ($LASTEXITCODE -eq 0 -or !(($log -join "`n").Contains('loop-check.wav : WAV loop [16, 19] (inclusive) at 32000 Hz: 4 samples at 32000 Hz before BRR alignment; no complete loop block remains.'))) {
    throw "Expected a WAV loop alignment diagnostic.`n$log"
}
[BitConverter]::GetBytes([int]79).CopyTo($wav,$chunk+56)
[IO.File]::WriteAllBytes($path,$wav)
& dotnet build $ProjectFile --nologo
if ($LASTEXITCODE) { throw 'Corrected WAV loop failed to compile' }
