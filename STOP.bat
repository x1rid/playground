@echo off
setlocal
echo stop>"%TEMP%\playground.stop"
taskkill /F /IM Overlay.exe >nul 2>&1
net session >nul 2>&1
if not "%errorlevel%"=="0" (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
cd /d "%~dp0"
if exist "logs\manifest.txt" (
    Restore.exe "logs\manifest.txt" -now
) else (
    Restore.exe -now
)
taskkill /F /IM InputLock.exe >nul 2>&1
endlocal
