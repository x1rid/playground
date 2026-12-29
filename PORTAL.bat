@echo off
setlocal
rem Visible launcher for troubleshooting. Starts the portal through
rem lib\portal-launch.ps1: uses the pre-approved scheduled task (no UAC) when it
rem is installed, otherwise elevates once.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0lib\portal-launch.ps1"
if errorlevel 1 pause
endlocal
