param([Parameter(Mandatory=$true)][string]$Mesen,[string]$Snes9xCore=$env:SNESCS_SNES9X)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$emu=(Resolve-Path -LiteralPath $Mesen).ProviderPath
function Test-Example([string]$ProjectPath,[string]$CartridgeProfile,[bool]$Libretro) {
    $project=Join-Path $root $ProjectPath
    $name=Split-Path $project -Leaf
    $options=@()
    $assembly=$name
    if($CartridgeProfile) { $options+=("-p:SnesCartridge="+$CartridgeProfile); $assembly="Cartridge-"+$CartridgeProfile }
    & dotnet build "$project\$name.csproj" @options --nologo -v:q
    if($LASTEXITCODE){throw "Build of $assembly"}
    $rom="bin/Debug/net10.0/$assembly.sfc"
    if($Libretro) {
        & python -X utf8 "$PSScriptRoot\Libretro.py" $Snes9xCore (Join-Path $project $rom)
        if($LASTEXITCODE){throw "Snes9x : $assembly"}
    } else {
        $p=Start-Process $emu -WorkingDirectory $project -ArgumentList "--testRunner --timeout=30 $rom verify.lua" -WindowStyle Hidden -Wait -PassThru
        if($p.ExitCode){throw "Mesen : $assembly, code $($p.ExitCode)"}
        Write-Host "Mesen : $assembly OK"
    }
}
& dotnet build "$root\Templates\Game\SnesGame.csproj" --nologo -v:q
if($LASTEXITCODE){throw 'SDK build'}
& dotnet "$root\Compiler\bin\Debug\net10.0\Compiler.dll" --verify-65816 "$PSScriptRoot\Compiler\65816.txt"
if($LASTEXITCODE){throw '65816 encodings'}
$cartridgeTests='Tests/Hardware/CartridgeTests'
foreach($example in 'TheCrossing','VideoModes'){Test-Example "Examples/$example" '' $false}
foreach($chip in 'SA1Cartridge','SuperFXCartridge'){Test-Example "Tests/Hardware/$chip" '' $false}
foreach($cartridgeProfile in 'OBC1','CX4','SDD1','SPC7110','SPC7110-RTC','HiROM-SRAM','LoROM-SRAM'){Test-Example $cartridgeTests $cartridgeProfile $false}
if($Snes9xCore) {
    Test-Example 'Examples/TheCrossing' '' $true
    foreach($cartridgeProfile in 'DSP1','DSP2','DSP3','DSP4','ST010','ST011','ST018','SRTC'){Test-Example $cartridgeTests $cartridgeProfile $true}
} else {Write-Host 'Optional Snes9x tests are available with SNESCS_SNES9X and 64-bit Python.'}
