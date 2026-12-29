@echo off
rem Run without admin (reduced control: input lock uses hooks only).
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Playground.ps1" -Unelevated %*
if errorlevel 1 pause
