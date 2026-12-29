@echo off
setlocal
rem DuplexSpy C2 launcher. Elevates once (firewall rule), then starts the server.
net session >nul 2>&1
if not "%errorlevel%"=="0" (
    set "DUPLEX_SELF=%~f0"
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath $env:DUPLEX_SELF -Verb RunAs"
    exit /b
)
netsh advfirewall firewall show rule name="DuplexSpy C2" | findstr /i "DuplexSpy C2" >nul 2>&1
if errorlevel 1 netsh advfirewall firewall add rule name="DuplexSpy C2" dir=in action=allow protocol=TCP localport=5001
cd /d "%~dp0duplexspy\c2"
start "" DuplexSpyCS.exe
endlocal
