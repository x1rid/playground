@echo off
setlocal
rem One-time installer for the pre-approved portal launcher.
rem After this, starting the portal (desktop shortcut / PORTAL.bat) needs NO UAC:
rem Task Scheduler starts it elevated from the PrankShowPortalLogon task.
rem
rem   PORTAL-AUTOSTART.bat          install + start now (one UAC prompt)
rem   PORTAL-AUTOSTART.bat remove   remove the task again
if /I "%~1"=="remove" (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0lib\autostart.ps1" -Mode Remove
) else (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0lib\autostart.ps1" -Mode Install
)
echo.
pause
endlocal
