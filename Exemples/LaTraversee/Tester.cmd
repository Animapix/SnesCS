@echo off
call "%~dp0..\..\Tester.cmd" projet "%~dp0." LaTraversee
exit /b %errorlevel%
