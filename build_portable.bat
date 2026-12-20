@echo off
rem exe with .NET 10 included
rem first build downloads .NET from nuget.org
setlocal
call "%~dp0build.bat" portable
set "RESULT=%errorlevel%"
set "STARTED=%cmdcmdline:"=%"
if not "%STARTED:build_portable.bat=%"=="%STARTED%" pause
exit /b %RESULT%
