@echo off
call "%~dp0..\..\Tester.cmd" projet "%~dp0." Banc-OBC1
exit /b %errorlevel%
