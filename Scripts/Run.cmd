@echo off
setlocal
pushd "%~dp0.." || exit /b 1
if /i "%~1"=="test" goto tests
if /i "%~1"=="suite" goto suite
if /i "%~1"=="bench" goto bench
if /i "%~1"=="project" goto project
set "game=%CD%\Templates\Game"
set "assembly=SnesGame"
goto play
:project
for %%I in ("%~2") do set "game=%%~fI"
set "assembly=%~3"
if not defined assembly for %%P in ("%game%\*.csproj") do set "assembly=%%~nP"
:play
dotnet build "%game%" --nologo
if errorlevel 1 goto failed
call :mesen
if errorlevel 1 goto failed
start "" "%emu%" "%game%\bin\Debug\net10.0\%assembly%.sfc"
goto done
:tests
rem Words after "test" pick sections by name, for example: Run.cmd test labels sprites
set "only="
:only
shift
if "%~1"=="" goto run_tests
set "only=%only% %~1"
goto only
:run_tests
call :mesen
if errorlevel 1 goto failed
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%CD%\Tests\TestSdk.ps1" -Mesen "%emu%" -Only "%only%"
if errorlevel 1 goto failed
goto done
:bench
call :mesen
if errorlevel 1 goto failed
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%CD%\Bench\Bench.ps1" -Mesen "%emu%" -Game "%~2" %3
if errorlevel 1 goto failed
goto done
:suite
call :mesen
if errorlevel 1 goto failed
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%CD%\Tests\TestExamples.ps1" -Mesen "%emu%"
if errorlevel 1 goto failed
:done
popd
exit /b 0
:mesen
set "emu=%MESEN_EXE%"
if defined emu goto check
set "emu=%CD%\Tools\Mesen\Mesen.exe"
if exist "%emu%" exit /b 0
for %%I in (Mesen.exe) do set "emu=%%~$PATH:I"
if defined emu exit /b 0
rem Fallback location for local installations.
set "emu=C:\snesdev\Mesen\Mesen.exe"
:check
if exist "%emu%" exit /b 0
echo Mesen not found. Set its path in MESEN_EXE.
exit /b 1
:failed
popd
exit /b 1
