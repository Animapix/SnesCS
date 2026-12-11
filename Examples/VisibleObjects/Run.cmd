@echo off
call "%~dp0..\..\Scripts\Run.cmd" project "%~dp0." VisibleObjects
exit /b %errorlevel%
