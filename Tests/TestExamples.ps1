param([Parameter(Mandatory=$true)][string]$Mesen,[string]$CoeurSnes9x=$env:SNESCS_SNES9X)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$emu=(Resolve-Path -LiteralPath $Mesen).ProviderPath
function Essayer([string]$ProjectPath,[string]$Profil,[bool]$Libretro) {
    $project=Join-Path $root $ProjectPath
    $Nom=Split-Path $project -Leaf
    $options=@()
    $assembly=$Nom
    if($Profil) { $options+=("-p:SnesCartridge="+$Profil); $assembly="Cartridge-"+$Profil }
    & dotnet build "$project\$Nom.csproj" @options --nologo -v:q
    if($LASTEXITCODE){throw "Compilation de $assembly"}
    $rom="bin/Debug/net10.0/$assembly.sfc"
    if($Libretro) {
        & python -X utf8 "$PSScriptRoot\Libretro.py" $CoeurSnes9x (Join-Path $project $rom)
        if($LASTEXITCODE){throw "Snes9x : $assembly"}
    } else {
        $p=Start-Process $emu -WorkingDirectory $project -ArgumentList "--testRunner --timeout=30 $rom verify.lua" -WindowStyle Hidden -Wait -PassThru
        if($p.ExitCode){throw "Mesen : $assembly, code $($p.ExitCode)"}
        Write-Host "Mesen : $assembly OK"
    }
}
& dotnet build "$root\Templates\Game\SnesGame.csproj" --nologo -v:q
if($LASTEXITCODE){throw 'Compilation du SDK'}
& dotnet "$root\Compiler\bin\Debug\net10.0\Compiler.dll" --verifier-65816 "$PSScriptRoot\Compiler\65816.txt"
if($LASTEXITCODE){throw 'Encodages 65816'}
$cartridgeTests='Tests/Hardware/CartridgeTests'
foreach($exemple in 'TheCrossing','VideoModes'){Essayer "Examples/$exemple" '' $false}
foreach($puce in 'SA1Cartridge','SuperFXCartridge'){Essayer "Tests/Hardware/$puce" '' $false}
foreach($profil in 'OBC1','CX4','SDD1','SPC7110','SPC7110-RTC','HiROM-SRAM','LoROM-SRAM'){Essayer $cartridgeTests $profil $false}
if($CoeurSnes9x) {
    Essayer 'Examples/TheCrossing' '' $true
    foreach($profil in 'DSP1','DSP2','DSP3','DSP4','ST010','ST011','ST018','SRTC'){Essayer $cartridgeTests $profil $true}
} else {Write-Host 'Tests facultatifs Snes9x disponibles avec SNESCS_SNES9X et Python 64 bits.'}
