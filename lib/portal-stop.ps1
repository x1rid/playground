# Stops the portal cleanly: asks it to release everything (and turn the monitor
# back on), then kills any leftover process and removes the firewall rule.
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$stopFlag = Join-Path $root 'logs\portal.stop'
New-Item -ItemType File -Path $stopFlag -Force -ErrorAction SilentlyContinue | Out-Null
Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -and $_.CommandLine -match 'portal-start\.ps1' -and $_.CommandLine -match '-Watchdog' } |
    ForEach-Object { & taskkill.exe /PID $_.ProcessId /T /F 2>&1 | Out-Null }
try { Invoke-WebRequest -UseBasicParsing 'http://localhost:5225/api/quit' -TimeoutSec 3 | Out-Null } catch { }
Start-Sleep -Milliseconds 700
Get-Process -Name Portal -ErrorAction SilentlyContinue | ForEach-Object {
    & taskkill.exe /PID $_.Id /T /F 2>&1 | Out-Null
}
& netsh.exe advfirewall firewall delete rule name="Playground Portal" 2>&1 | Out-Null
Write-Output 'portal stopped, inputs released, firewall rule removed'
