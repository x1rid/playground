$ErrorActionPreference = 'Continue'
$log = 'C:\ADMIN\logs\portal.log'
$res = 'C:\ADMIN\lib\_fix-result.txt'
$out = ''

function Try-PortalStart {
    & 'C:\ADMIN\lib\portal-start.ps1' -NoBrowser | Out-Null
    Start-Sleep -Seconds 3
}

# --- attempt 1: plain elevated start ---
Try-PortalStart
$tail = Get-Content $log -Tail 6
$out += "attempt1:`r`n" + ($tail -join "`r`n") + "`r`n"

if ($tail -match 'busy') {
    $out += "-- port busy: bouncing network adapters --`r`n"
    $ups = @(Get-NetAdapter | Where-Object { $_.Status -eq 'Up' })
    foreach ($a in $ups) {
        $out += "disabling $($a.InterfaceName)`r`n"
        Disable-NetAdapter -InterfaceName $a.InterfaceName -Confirm:$false -ErrorAction SilentlyContinue
    }
    Start-Sleep -Seconds 3
    foreach ($a in $ups) { Enable-NetAdapter -InterfaceName $a.InterfaceName -ErrorAction SilentlyContinue | Out-Null }
    Start-Sleep -Seconds 6

    # --- attempt 2: start again after the bounce ---
    Try-PortalStart
    $tail = Get-Content $log -Tail 6
    $out += "attempt2:`r`n" + ($tail -join "`r`n") + "`r`n"
}

# final HTTP verdict
try {
    $r = Invoke-WebRequest -UseBasicParsing 'http://localhost:5225/api/state' -TimeoutSec 4
    $out += "http: $($r.StatusCode)`r`n"
} catch { $out += "http: FAILED ($($_.Exception.Message))`r`n" }

Set-Content -Path $res -Value $out
