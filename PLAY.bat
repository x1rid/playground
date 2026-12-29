@echo off
setlocal
rem Elevated launcher: one UAC prompt per show, then the engine exits.
net session >nul 2>&1
if not "%errorlevel%"=="0" (
    set "PLAYGROUND_SELF=%~f0"
    set "PLAYGROUND_ARGS=%*"
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath $env:PLAYGROUND_SELF -ArgumentList $env:PLAYGROUND_ARGS -Verb RunAs"
    exit /b
)
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Playground.ps1" %*
if errorlevel 1 pause
endlocal
