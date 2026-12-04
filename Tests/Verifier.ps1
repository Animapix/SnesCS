param([Parameter(Mandatory=$true)][string]$Mesen)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dotnet = (Get-Command dotnet.exe).Source
$Mesen = (Resolve-Path -LiteralPath $Mesen).ProviderPath
$work = Join-Path ([IO.Path]::GetTempPath()) ("SnesCS test " + [guid]::NewGuid())
$project = Join-Path $work 'Projet autonome'
New-Item -ItemType Directory -Path $project | Out-Null
function Build-Rom {
    & $dotnet build MonJeu.csproj --disable-build-servers --nologo
    if ($LASTEXITCODE) { throw "Echec de compilation dans $project" }
}
function Test-Rom($script) {
    $rom = 'bin/Debug/net10.0/MonJeu.sfc'
    $p = Start-Process -FilePath $Mesen -WorkingDirectory $project -WindowStyle Hidden -Wait -PassThru -ArgumentList "--testRunner --timeout=12 $rom $script"
    if ($p.ExitCode -ne 0) { throw "Mesen : code $($p.ExitCode) ($script)" }
}
Push-Location $project
try {
    Copy-Item "$root\*.cs","$root\MonJeu.csproj","$root\NuGet.Config" .
    New-Item -ItemType Directory Compilateur | Out-Null
    Copy-Item "$root\Compilateur\*.cs","$root\Compilateur\*.csproj" Compilateur
    Copy-Item "$root\Ressources" . -Recurse
    Copy-Item "$root\SDK" . -Recurse
    Copy-Item "$root\Natif" . -Recurse
    $env:PATH = "$(Split-Path $dotnet);$env:SystemRoot\System32;$env:SystemRoot"
    $env:DOTNET_CLI_HOME = Join-Path $work 'profil'
    $env:NUGET_PACKAGES = Join-Path $work 'paquets'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'
    foreach ($name in 'SNES_BASH','PVSNESLIB_HOME','MSYSTEM','MESEN_EXE') {
        [Environment]::SetEnvironmentVariable($name, $null, 'Process')
    }
    $source = [IO.File]::ReadAllText("$project\Player.cs")
    $pattern = 'const int Speed\s*=\s*\d+\s*;'
    if ($source -notmatch $pattern) { throw 'Constante Speed introuvable dans Player.cs' }
    $lua = [IO.File]::ReadAllText("$PSScriptRoot\deux-joueurs.lua")
    foreach ($speed in 2,4) {
        [IO.File]::WriteAllText("$project\Player.cs", ($source -replace $pattern,"const int Speed = $speed;"))
        [IO.File]::WriteAllText("$project\test.lua", "local speed = $speed" + [Environment]::NewLine + $lua)
        Build-Rom
        Test-Rom 'test.lua'
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $hash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes("$project\bin\Debug\net10.0\MonJeu.sfc"))).Replace("-","") }
        finally { $sha.Dispose() }
        if ($speed -eq 2) { $original = $hash }
        elseif ($hash -eq $original) { throw 'ROM identique apres changement de vitesse' }
        Write-Host "Vitesse $speed validee dans Mesen. SHA-256 $hash"
    }
    [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Entiers.cs.txt"))
    Copy-Item "$PSScriptRoot\entiers.lua" entiers.lua
    Build-Rom
    Test-Rom 'entiers.lua'
    [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\TableauxRam.cs.txt"))
    Copy-Item "$PSScriptRoot\tableaux-ram.lua" tableaux-ram.lua
    Build-Rom
    Test-Rom 'tableaux-ram.lua'
    [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Tilemap.cs.txt"))
    Copy-Item "$PSScriptRoot\tilemap.lua" tilemap.lua
    Build-Rom
    Test-Rom 'tilemap.lua'
    [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\ActiveArea.cs.txt"))
    Copy-Item "$PSScriptRoot\active-area.lua" active-area.lua
    Build-Rom
    Test-Rom 'active-area.lua'
    [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\CollisionGroup.cs.txt"))
    Build-Rom
    Test-Rom 'active-area.lua'
    [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\SpriteFrames.cs.txt"))
    Build-Rom
    Test-Rom 'active-area.lua'
    [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\LdtkFields.cs.txt"))
    Copy-Item "$PSScriptRoot\LdtkFields.ldtk" Fixture.ldtk
    Copy-Item "$PSScriptRoot\LdtkTiles.ldtk" Tiles.ldtk
    Copy-Item "$PSScriptRoot\ldtk-fields.lua" ldtk-fields.lua
    Build-Rom
    Test-Rom 'ldtk-fields.lua'
    [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Stream.cs.txt"))
    Copy-Item "$PSScriptRoot\Stream.ldtk","$PSScriptRoot\stream.lua" .
    Build-Rom
    Test-Rom 'stream.lua'
    New-Item -ItemType Directory Outils | Out-Null
    Copy-Item "$root\Outils\Asar" Outils -Recurse
    New-Item -ItemType Directory Sounds | Out-Null
    Copy-Item "$root\Exemples\LaTraversee\Audio\impact.wav" Sounds
    [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\AudioWav.cs.txt"))
    Copy-Item "$PSScriptRoot\audio-wav.lua" audio-wav.lua
    Build-Rom
    Test-Rom 'audio-wav.lua'
    Copy-Item "$PSScriptRoot\Chord.mid" Sounds
    [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\MusicChord.cs.txt"))
    Copy-Item "$PSScriptRoot\music-chord.lua" music-chord.lua
    Build-Rom
    Test-Rom 'music-chord.lua'
    Write-Host 'Entiers 32 bits, division, tableaux, champs statiques, appels virtuels et allocations valides.'
    [IO.File]::WriteAllText("$project\Game.cs", 'class Game { static void Main() => System.Console.WriteLine("PC"); }')
    $diagnostic = & $dotnet build MonJeu.csproj --disable-build-servers --nologo
    if ($LASTEXITCODE -eq 0 -or ($diagnostic -join ' ') -notmatch 'Game.Main, IL_[0-9A-F]+') {
        throw 'Diagnostic IL attendu pour le programme hors profil.'
    }
    Write-Host 'Instruction hors profil refusee avec methode et position IL.'
    $success = $true
}
finally {
    Pop-Location
    if ($success -and (Split-Path $work -Parent) -eq ([IO.Path]::GetTempPath().TrimEnd('\'))) {
        Remove-Item -LiteralPath $work -Recurse -Force
    } else { Write-Host "Copie de diagnostic : $work" }
}


