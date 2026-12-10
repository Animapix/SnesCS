# Test section 'audio'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
New-Item -ItemType Directory -Path "$work/Tools" | Out-Null
Copy-Item -LiteralPath "$root/Tools/Asar" -Destination "$work/Tools" -Recurse
New-Item -ItemType Directory Sounds | Out-Null
Copy-Item "$root\Examples\TheCrossing\Audio\impact.wav" Sounds
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\Audio\AudioWav.cs.txt"))
Copy-Item "$tests\Audio\audio-wav.lua" audio-wav.lua
Build-Rom
Test-Rom 'audio-wav.lua'
Copy-Item "$tests\Audio\Chord.mid" Sounds
[IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$tests\Audio\MusicChord.cs.txt"))
Copy-Item "$tests\Audio\music-chord.lua" music-chord.lua
Build-Rom
Test-Rom 'music-chord.lua'
Copy-Item Sounds/impact.wav Sounds/jump.wav
Copy-Item Sounds/impact.wav Sounds/shot.wav
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Audio/SoundEffects.cs.txt"))
Copy-Item "$tests/Audio/sound-effects.lua" .
Build-Rom
Test-Rom 'sound-effects.lua'
Copy-Item Sounds/impact.wav Sounds/coin.wav
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Audio/TwoEffects.cs.txt"))
foreach ($voices in 1,2) {
    & $dotnet build SnesGame.csproj "-p:SnesSoundEffectVoices=$voices" -nodeReuse:false --nologo
    if ($LASTEXITCODE) { throw "Sound effect build failed ($voices voices)" }
    [IO.File]::WriteAllText("$project/two-effects.lua", "local voices=$voices" + [Environment]::NewLine + [IO.File]::ReadAllText("$tests/Audio/two-effects.lua"))
    Test-Rom 'two-effects.lua'
}
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Audio/Panning.cs.txt"))
Copy-Item "$tests/Audio/panning.lua" .
& $dotnet build SnesGame.csproj -p:SnesSoundEffectVoices=2 -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Stereo panning ROM build failed' }
Test-Rom 'panning.lua'
Copy-Item "$tests/Audio/envelope-tone.wav" Sounds
Copy-Item "$tests/Audio/envelope.lua" .
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Audio/Envelope.cs.txt"))
& $dotnet build SnesGame.csproj -p:SnesRegion=PAL -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Envelope ROM build failed' }
Test-Rom 'envelope.lua'
& "$tests/Audio/WavLoop.ps1" SnesGame.csproj
Copy-Item "$tests/Audio/wav-loop.lua" .
Test-Rom 'wav-loop.lua'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Audio/GroupVolume.cs.txt"))
Copy-Item "$tests/Audio/group-volume.lua" .
$audioBuild = & $dotnet build SnesGame.csproj -p:SnesRegion=PAL -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw ($audioBuild -join [Environment]::NewLine) }
$report = @($audioBuild | Select-String 'Audio RAM: (\d+)/65536 bytes allocated, (\d+) free')
if ($report.Count -ne 1) { throw 'Expected one audio RAM budget' }
$numbers = $report[0].Matches[0].Groups
if ([int]$numbers[1].Value + [int]$numbers[2].Value -ne 65536) { throw 'Incorrect audio RAM total' }
Test-Rom 'group-volume.lua'
# Echo: 64 ms reserve 8 KB at the top of the audio RAM, cleared before use, samples untouched.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Audio/Echo.cs.txt"))
Copy-Item "$tests/Audio/echo.lua" .
$echoBuild = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw ($echoBuild -join [Environment]::NewLine) }
$echoReport = @($echoBuild | Select-String 'Audio RAM: (\d+)/65536 bytes allocated, (\d+) free .*SDK echo buffer 8192 for 64 ms, alignment 192')
if ($echoReport.Count -ne 1) { throw "Expected the echo in the audio RAM budget.`n$($echoBuild -join "`n")" }
$numbers = $echoReport[0].Matches[0].Groups
if ([int]$numbers[1].Value + [int]$numbers[2].Value -ne 65536) { throw 'Incorrect audio RAM total with echo' }
Test-Rom 'echo.lua'
# The delay sizes the reserved memory: it must be a constant.
[IO.File]::WriteAllText("$project/Game.cs", "using SuperNes;`nclass Game`n{`n    static void Main() { Audio.Initialize(); int delay = Bus.Read8(0); Audio.EnableEcho(delay); }`n}`n")
$diagnostic = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE -eq 0 -or ($diagnostic -join ' ') -notmatch 'Game\.cs\(4,\d+\): error SNES002: Audio\.EnableEcho needs a constant delay from 1 to 240 ms') {
    throw "Expected diagnostic SNES002 on line 4 of Game.cs.`n$($diagnostic -join "`n")"
}
foreach ($room in 'A','B') {
    Copy-Item "$tests/Audio/scene-$($room.ToLowerInvariant()).wav" "Sounds/$room.wav"
    Copy-Item "$tests/Audio/Chord.mid" "Sounds/$room.mid"
    ConvertTo-Json -InputObject @("$room.wav") -Compress | Set-Content "Sounds/$room.audio.json"
    ConvertTo-Json -InputObject @(@{ Wave="$room.wav"; Root=60 }) -Compress | Set-Content "Sounds/$room.bank.json"
}
Copy-Item "$tests/Audio/scene-banks.lua" .
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Audio/SceneBanks.cs.txt"))
& $dotnet build SnesGame.csproj -p:SnesRegion=PAL -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Scene bank ROM build failed' }
# The budget report counts every part of the cartridge and keeps the fullest audio bank.
$budget = Get-Content 'obj/Debug/net10.0/snes-budget.json' -Raw | ConvertFrom-Json
$parts = $budget.rom.parts
$partsSum = $parts.code + $parts.graphics + $parts.levels + $parts.audio + $parts.text + $parts.other
if ($budget.version -ne 1 -or $budget.region -ne 'PAL' -or $budget.rom.used -ne $partsSum -or $parts.code -le 0 -or $parts.audio -le 0 `
    -or $budget.rom.size -ne (Get-Item 'bin/Debug/net10.0/SnesGame.sfc').Length -or $budget.audio.banks -lt 3 `
    -or $budget.audio.used -gt 65536 -or $budget.variables.used -le 0 -or $budget.variables.used -gt $budget.variables.limit `
    -or $budget.stack.used -le 0 -or $budget.stack.used -gt $budget.stack.limit) {
    throw "Inconsistent budget report.`n$(Get-Content 'obj/Debug/net10.0/snes-budget.json' -Raw)"
}
Test-Rom 'scene-banks.lua'
