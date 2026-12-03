@echo off
setlocal
set "nom=%~1"
if not defined nom set /p "nom=Nom du jeu : "
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0SDK\CreerProjet.ps1" -Nom "%nom%"
exit /b %errorlevel%
