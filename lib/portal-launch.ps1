param(
    [switch]$NoBrowser
)

# Start the input portal.
#
# If the pre-approved scheduled task (PlaygroundPortalLogon) is installed, run it:
# the Task Scheduler service starts portal-start.ps1 elevated, so there is NO
# UAC prompt. If the task is missing, fall back to a normal UAC elevation.
# This file is what PORTAL.bat and PORTAL-HIDDEN.vbs call.

$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$task = 'PlaygroundPortalLogon'
$portalStart = Join-Path $PSScriptRoot 'portal-start.ps1'
$url = 'http://localhost:5225/'

function Open-PortalPage
{
    if ($NoBrowser) { return }
    try { Start-Process $url } catch { }
}

& schtasks.exe /query /tn $task 2>&1 | Out-Null
if ($LASTEXITCODE -eq 0)
{
    $out = & schtasks.exe /run /tn $task 2>&1
    if ($LASTEXITCODE -eq 0)
    {
        Start-Sleep -Milliseconds 1600
        Open-PortalPage
        return
    }
    # Task exists but could not be run (permissions/disabled): fall through.
}

# No usable task: request elevation the old way (one UAC prompt).
$ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$argLine = '-NoProfile -ExecutionPolicy Bypass -File "' + $portalStart + '"'
if ($NoBrowser) { $argLine += ' -NoBrowser' }
Start-Process -FilePath $ps -ArgumentList $argLine -Verb RunAs
