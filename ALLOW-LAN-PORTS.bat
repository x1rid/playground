@echo off
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "New-NetFirewallRule -DisplayName 'MeshCentral HTTPS 4430' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 4430 -ErrorAction SilentlyContinue | Out-Null;" ^
  "New-NetFirewallRule -DisplayName 'MeshCentral HTTP 8080' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 8080 -ErrorAction SilentlyContinue | Out-Null;" ^
  "New-NetFirewallRule -DisplayName 'RustDesk Server TCP' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 21115-21119 -ErrorAction SilentlyContinue | Out-Null;" ^
  "New-NetFirewallRule -DisplayName 'RustDesk Server UDP' -Direction Inbound -Action Allow -Protocol UDP -LocalPort 21116 -ErrorAction SilentlyContinue | Out-Null;" ^
  "Write-Host 'Done. Allowed TCP 4430, 8080, 21115-21119 and UDP 21116.'"
pause
