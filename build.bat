@echo off
rem build.bat = small exe, needs .NET 10
rem build.bat portable = big exe, .NET 10 included
rem build.bat clean = delete bin and obj first
setlocal
cd /d "%~dp0"
set "RESULT=1"
set "OUT=dist"
set "OPTIONS="

if /i "%~1"=="" goto check
if /i "%~1"=="clean" goto clean
if /i "%~1"=="portable" goto portable
echo Unknown option "%~1". Use: build.bat [clean ^| portable]
goto end

:portable
set "OUT=dist_portable"
set "OPTIONS=-p:SelfContained=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true"
goto check

:clean
rem dist stays, it may have your settings
if exist bin rmdir /s /q bin
if exist obj rmdir /s /q obj

:check
where dotnet >nul 2>nul
if errorlevel 1 goto nosdk
dotnet --list-sdks | findstr /r "^10\. ^[1-9][1-9]\." >nul
if errorlevel 1 goto nosdk

echo Building RegionRec...
dotnet publish RegionRec.csproj -c Release -o %OUT% %OPTIONS% --nologo -v quiet
if errorlevel 1 goto failed
echo.
echo Done: "%~dp0%OUT%\RegionRec.exe"
set "RESULT=0"
goto end

:nosdk
echo The .NET 10 SDK is needed to build. Get it from https://dotnet.microsoft.com/download
goto end

:failed
echo.
echo The build failed. If the message says access is denied, RegionRec is still running:
echo right-click its tray icon, choose Exit, and try again.

:end
rem pause if double-clicked. quotes removed so & in a path can't run anything
set "STARTED=%cmdcmdline:"=%"
if "%~1"=="" if not "%STARTED:build.bat=%"=="%STARTED%" pause
exit /b %RESULT%
