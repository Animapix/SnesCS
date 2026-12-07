param([string]$Mesen, [string]$Project)
$ErrorActionPreference = 'Stop'
# Unique ROM names isolate emulated batteries from games and other test runs.
$session = [guid]::NewGuid().ToString('N')
function Build-TestRom($source, $profile, $label) {
    [IO.File]::WriteAllText("$Project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/$source.cs.txt"))
    & dotnet build "$Project/SnesGame.csproj" "-p:SnesCartridge=$profile" --disable-build-servers --nologo
    if ($LASTEXITCODE) { throw "Failed to build $source ($profile)" }
    Copy-Item "$Project/bin/Debug/net10.0/SnesGame.sfc" "$Project/$label-$session.sfc"
}
function Run-TestRom($label, $script) {
    $p = Start-Process $Mesen -WorkingDirectory $Project -WindowStyle Hidden -Wait -PassThru -ArgumentList "--testRunner --timeout=12 $label-$session.sfc $script"
    if ($p.ExitCode) { throw "$label / $script failed in Mesen: $($p.ExitCode)" }
}
Copy-Item "$PSScriptRoot/save-counter.lua" $Project
Build-TestRom Counter LoROM-SRAM Counter
Run-TestRom Counter save-counter.lua
$interrupt = [IO.File]::ReadAllText("$PSScriptRoot/interrupt-counter.lua")
$restart = [IO.File]::ReadAllText("$PSScriptRoot/restart-counter.lua")
# Allow successively longer prefixes of the eleven writes, including the final commit.
foreach ($count in 0..11) {
    $expectedCount = if ($count -eq 11) { 4 } else { 3 }
    [IO.File]::WriteAllText("$Project/interrupt-counter.lua", "local allowedWrites = $count" + [Environment]::NewLine + $interrupt)
    [IO.File]::WriteAllText("$Project/restart-counter.lua", "local expectedCount = $expectedCount" + [Environment]::NewLine + $restart)
    Run-TestRom Counter interrupt-counter.lua
    Run-TestRom Counter restart-counter.lua
}
foreach ($profile in 'Standard','LoROM-SRAM','HiROM-SRAM') {
    $expected = if ($profile -eq 'Standard') { 9 } else { 8 }
    [IO.File]::WriteAllText("$Project/sram-result.lua", "emu.addMemoryCallback(function(_,v) emu.stop(v==$expected and 0 or 1) end,emu.callbackType.write,0x7f0000,0x7f0000)")
    Build-TestRom SramChecks $profile $profile
    Run-TestRom $profile sram-result.lua
}
