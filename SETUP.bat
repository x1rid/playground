@echo off
setlocal
rem One-time setup: build helpers, create folders + shortcuts, lock permissions.
net session >nul 2>&1
if not "%errorlevel%"=="0" (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0lib\setup.ps1" %*
echo.
pause
endlocal
