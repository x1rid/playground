param(
    [int]$Port = 5225,
    [string]$Bind = '0.0.0.0',
    [switch]$NoBrowser,
    [switch]$LocalOnly,
    [switch]$Watchdog
)

# Starts the input portal (elevated) with a single firewall rule, binds it to the
# LAN and opens the page. No console window is shown when called from the hidden
# launchers (PORTAL-HIDDEN.vbs / the desktop shortcut).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'Portal.exe'
$stopFlag = Join-Path $root 'logs\portal.stop'
if (-not (Test-Path -LiteralPath $exe)) { throw "Portal.exe not found next to $root" }
if ($LocalOnly) { $Bind = '127.0.0.1' }

if ($Watchdog) {
    $ErrorActionPreference = 'Continue'
    $logFile = Join-Path $root 'logs\portal.log'
    while (-not (Test-Path -LiteralPath $stopFlag)) {
        Start-Sleep -Seconds 3
        if (Test-Path -LiteralPath $stopFlag) { break }
        $proc = Get-Process -Name Portal -ErrorAction SilentlyContinue
        if (-not $proc) {
            $ts = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'
            Add-Content -LiteralPath $logFile -Value "$ts WATCHDOG restarting Portal.exe" -ErrorAction SilentlyContinue
            Start-Process -FilePath $exe -ArgumentList @([string]$Port, $Bind) -WorkingDirectory $root
            Start-Sleep -Seconds 2
        }
    }
    exit 0
}

if (Test-Path -LiteralPath $stopFlag) { Remove-Item -LiteralPath $stopFlag -Force -ErrorAction SilentlyContinue }

cmd /c "net session >nul 2>&1"
$isAdmin = ($LASTEXITCODE -eq 0)
if (-not $isAdmin) { Write-Warning 'portal-start running unelevated (reduced control; firewall rule unchanged)' }

# The firewall rule is deliberately removed by PORTAL-STOP, so always re-add it
# here instead of only on a fresh start. Without it the portal answers on
# localhost while the LAN silently fails.
if ($isAdmin -and $Bind -ne '127.0.0.1') {
    try {
        & netsh.exe advfirewall firewall delete rule name="Playground Portal" 2>&1 | Out-Null
        & netsh.exe advfirewall firewall add rule name="Playground Portal" dir=in action=allow protocol=TCP localport=$Port profile=any 2>&1 | Out-Null
    } catch { }
}

# Kill a stale instance instead of saying "already running": a portal left in
# another session (or from an older Portal.exe) serves the page but cannot touch
# this desktop, and it also blocks a real start.
$console = (Get-Process -Id $PID).SessionId
$exeTime = (Get-Item -LiteralPath $exe).LastWriteTime
$existing = @(Get-Process -Name Portal -ErrorAction SilentlyContinue)
$stale = @()
foreach ($p in $existing) {
    $why = $null
    if ($p.SessionId -ne $console) { $why = "wrong session ($($p.SessionId) != $console)" }
    elseif ($exeTime -gt $p.StartTime) { $why = 'older build than Portal.exe' }
    if ($why) { $stale += [pscustomobject]@{ Process = $p; Why = $why } }
}
if ($stale.Count -gt 0) {
    if (-not $isAdmin) { Write-Warning 'stale portal found but not elevated; cannot replace it' }
    else {
        foreach ($s in $stale) {
            Write-Output ("restarting stale portal pid {0}: {1}" -f $s.Process.Id, $s.Why)
            & taskkill.exe /PID $s.Process.Id /T /F 2>&1 | Out-Null
        }
        Start-Sleep -Milliseconds 700
        $existing = @(Get-Process -Name Portal -ErrorAction SilentlyContinue)
    }
}

if ($existing.Count -gt 0) {
    Write-Output 'portal already running'
} else {
    Start-Process -FilePath $exe -ArgumentList @([string]$Port, $Bind) -WorkingDirectory $root
    Start-Sleep -Milliseconds 1200
}

$wdRunning = @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -and $_.CommandLine -match 'portal-start\.ps1' -and $_.CommandLine -match '-Watchdog' })
if ($wdRunning.Count -eq 0) {
    Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -ArgumentList @(
        '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath,
        '-Port', [string]$Port, '-Bind', $Bind, '-Watchdog'
    ) -WorkingDirectory $root
}

if (-not $NoBrowser) { Start-Process ("http://localhost:$Port/") }

Write-Output ("portal: http://localhost:{0}/" -f $Port)
if ($Bind -ne '127.0.0.1') {
    Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
        Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
        ForEach-Object { Write-Output ("lan:    http://{0}:{1}/" -f $_.IPAddress, $Port) }
}

# Start the LAN remote-control relay (rc\server.py) alongside the portal. It
# serves the Remote tab on :443/:8080 and tunnels to guacd; it is a plain TCP
# listener (no elevation) so it can run in the interactive session. Skipped when
# the folder is absent or a relay is already running.
$relay = Join-Path $root 'rc\server.py'
if (Test-Path -LiteralPath $relay) {
    $running = @(Get-CimInstance Win32_Process -Filter "Name='pythonw.exe' OR Name='python.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -and $_.CommandLine -match 'rc\\server\.py' })
    if ($running.Count -gt 0) {
        Write-Output ("relay already running (pid {0})" -f $running[0].ProcessId)
    } else {
        try {
            Start-Process -FilePath 'pythonw.exe' -ArgumentList @($relay, '--no-firewall') -WorkingDirectory (Join-Path $root 'rc')
            Write-Output 'relay: https://<this-pc>/  (Remote tab)'
        } catch { Write-Warning "relay did not start: $($_.Exception.Message)" }
    }
}
