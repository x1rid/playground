# Stops a running show: signals the engine, kills overlays, restores volume and
# the manifest, then removes blockers. Used by STOP-HIDDEN.vbs / Stop Playground.
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
Set-Content -LiteralPath (Join-Path $env:TEMP 'playground.stop') -Value 'stop' -Force
Get-Process -Name Overlay, InputLock, KeyBlock -ErrorAction SilentlyContinue | ForEach-Object {
    & taskkill.exe /PID $_.Id /T /F 2>&1 | Out-Null
}
$restore = Join-Path $root 'Restore.exe'
if (Test-Path -LiteralPath $restore) {
    $manifest = Join-Path $root 'logs\manifest.txt'
    if (Test-Path -LiteralPath $manifest) { & $restore $manifest '-now' | Out-Null }
    else { & $restore '-now' | Out-Null }
}
Write-Output 'show stopped and restore requested'
