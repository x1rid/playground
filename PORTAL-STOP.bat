@echo off
setlocal
rem Visible stop helper. The desktop "Stop Portal" shortcut does the same silently.
net session >nul 2>&1
if not "%errorlevel%"=="0" (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0lib\portal-stop.ps1"
endlocal
