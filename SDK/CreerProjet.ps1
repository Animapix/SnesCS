param([Parameter(Mandatory=$true)][string]$Nom)
$ErrorActionPreference='Stop'
if($Nom -notmatch '^[\p{L}0-9][\p{L}0-9 _-]{0,59}$' -or $Nom.EndsWith(' ')){throw 'Nom de projet invalide.'}
$root=Split-Path $PSScriptRoot
$projects=Join-Path $root 'Mes jeux'
$dir=Join-Path $projects $Nom
if(Test-Path -LiteralPath $dir){throw "Ce projet existe : $dir"}
New-Item -ItemType Directory -Force $projects | Out-Null
New-Item -ItemType Directory $dir | Out-Null
$code=[IO.File]::ReadAllText("$root\Jeu.cs").Replace('ConsoleSnes.Demarrer();','ConsoleSnes.Demarrer();
        Video.Eteindre();
        if (!Graphismes.ChargerSprite("champignon.png")) return;
        Video.Luminosite(15);')
[IO.File]::WriteAllText("$dir\Jeu.cs",$code)
$joueur=[IO.File]::ReadAllText("$root\Joueur.cs").Replace('ConsoleSnes.PlacerSprite','Graphismes.AfficherSprite')
[IO.File]::WriteAllText("$dir\Joueur.cs",$joueur)
New-Item -ItemType Directory "$dir\Ressources" | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\Modele\champignon.png" -Destination "$dir\Ressources"
Copy-Item -LiteralPath "$root\.vscode" -Destination $dir -Recurse
@(
    '<Project Sdk="Microsoft.NET.Sdk">'
    '  <Import Project="../../SDK/SnesCS.targets"/>'
    '</Project>'
) | Set-Content -Encoding UTF8 (Join-Path $dir 'MonJeu.csproj')
@(
    '@echo off'
    'call "%~dp0..\..\Tester.cmd" projet "%~dp0."'
    'exit /b %errorlevel%'
) | Set-Content -Encoding ASCII (Join-Path $dir 'Tester.cmd')
Write-Host "Ouvrez ce dossier dans VS Code puis appuyez sur F5 : $dir"
