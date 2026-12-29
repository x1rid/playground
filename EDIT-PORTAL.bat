@echo off
setlocal
rem Open portal.html in an elevated Notepad so you can edit it.
rem C:\ADMIN is read-only for normal users; the portal serves the file live,
rem so save + refresh the browser tab to see the change.
net session >nul 2>&1
if not "%errorlevel%"=="0" (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
cd /d "%~dp0"
if not exist "portal.html" (
    echo portal.html is missing. Portal.exe is using its built-in page.
    echo Delete and re-create the file, or ask for help to dump the built-in copy.
    pause
    exit /b 1
)
start "" notepad.exe "%~dp0portal.html"
endlocal
