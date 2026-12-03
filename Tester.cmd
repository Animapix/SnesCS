@echo off
setlocal
pushd "%~dp0" || exit /b 1
if /i "%~1"=="test" goto tests
if /i "%~1"=="suite" goto suite
if /i "%~1"=="projet" goto projet
set "jeu=%CD%"
set "assembly=MonJeu"
goto jouer
:projet
for %%I in ("%~2") do set "jeu=%%~fI"
set "assembly=%~3"
if not defined assembly set "assembly=MonJeu"
:jouer
dotnet build "%jeu%" --nologo
if errorlevel 1 goto failed
call :mesen
if errorlevel 1 goto failed
start "" "%emu%" "%jeu%\bin\Debug\net10.0\%assembly%.sfc"
goto done
:tests
call :mesen
if errorlevel 1 goto failed
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%CD%\Tests\Verifier.ps1" -Mesen "%emu%"
if errorlevel 1 goto failed
goto done
:suite
call :mesen
if errorlevel 1 goto failed
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%CD%\Tests\Exemples.ps1" -Mesen "%emu%"
if errorlevel 1 goto failed
:done
popd
exit /b 0
:mesen
set "emu=%MESEN_EXE%"
if defined emu goto check
set "emu=%CD%\Outils\Mesen\Mesen.exe"
if exist "%emu%" exit /b 0
for %%I in (Mesen.exe) do set "emu=%%~$PATH:I"
if defined emu exit /b 0
rem Emplacement de secours pour les installations locales.
set "emu=C:\snesdev\Mesen\Mesen.exe"
:check
if exist "%emu%" exit /b 0
echo Mesen introuvable. Indiquez son chemin dans MESEN_EXE.
exit /b 1
:failed
popd
exit /b 1
