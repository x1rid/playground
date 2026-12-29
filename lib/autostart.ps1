param(
    [ValidateSet('Install', 'Remove', 'Run')]
    [string]$Mode = 'Install',
    [string]$TaskName = 'PlaygroundPortalLogon',
    [switch]$NoStart
)

# Pre-approve elevation for the input portal with a Scheduled Task.
#
# Windows has no per-app "always allow" UAC setting. A task registered with
# "Run with highest privileges" is launched by the Task Scheduler service, which
# is already elevated, so Portal.exe starts elevated in the interactive session
# with NO UAC prompt. This is the clean way to avoid a prompt on every launch.
#
#   autostart.ps1 -Mode Install   register the task (+ firewall rule), start now
#   autostart.ps1 -Mode Remove    delete the task
#   autostart.ps1 -Mode Run       start the portal through the task (no prompt)
#
# Install/Remove self-elevate (one UAC prompt). Run does not need elevation.
# The task is a normal installed component; remove it with -Mode Remove, or with
# setup.ps1 -RemoveStartup.

$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$logDir = Join-Path $root 'logs'
try { New-Item -ItemType Directory -Force -Path $logDir | Out-Null } catch { }
$logPath = Join-Path $logDir 'autostart.log'

function Write-Log([string]$m)
{
    $line = ('{0:yyyy-MM-dd HH:mm:ss} {1}' -f (Get-Date), $m)
    try { Add-Content -LiteralPath $logPath -Value $line } catch { }
    Write-Output $line
}

function Test-Admin
{
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

$isAdmin = Test-Admin

# --- Run: trigger the registered task (no elevation, no UAC) ----------------
if ($Mode -eq 'Run')
{
    $chk = & schtasks.exe /query /tn $TaskName 2>&1
    if ($LASTEXITCODE -ne 0)
    {
        Write-Log "task '$TaskName' is not installed"
        exit 2
    }
    $out = & schtasks.exe /run /tn $TaskName 2>&1
    Write-Log ("run task '$TaskName': " + (($out | Out-String).Trim()))
    exit 0
}

# --- Install / Remove: need administrator ----------------------------------
if (-not $isAdmin)
{
    Write-Log "requesting elevation for $Mode (one UAC prompt)"
    $ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $argLine = '-NoProfile -ExecutionPolicy Bypass -File "' + $PSCommandPath + '" -Mode ' + $Mode + ' -TaskName "' + $TaskName + '"'
    if ($NoStart) { $argLine += ' -NoStart' }
    try
    {
        $p = Start-Process -FilePath $ps -ArgumentList $argLine -Verb RunAs -Wait -PassThru
        Write-Log ("elevated child exit=" + $p.ExitCode)
        exit $p.ExitCode
    }
    catch
    {
        Write-Log ("elevation cancelled or failed: " + $_.Exception.Message)
        exit 1
    }
}

# --- Remove ----------------------------------------------------------------
if ($Mode -eq 'Remove')
{
    $out = & schtasks.exe /delete /tn $TaskName /f 2>&1
    if ($LASTEXITCODE -eq 0) { Write-Log "removed task '$TaskName'" }
    else { Write-Log ("remove task: " + (($out | Out-String).Trim())) }
    exit 0
}

# --- Install ---------------------------------------------------------------
$portalStart = Join-Path $root 'lib\portal-start.ps1'
if (-not (Test-Path -LiteralPath $portalStart)) { Write-Log "missing $portalStart"; exit 1 }

# Firewall rule for LAN access (kept until PORTAL-STOP removes it).
$fw = & netsh.exe advfirewall firewall show rule name="Playground Portal" 2>&1
if (($fw | Out-String) -notmatch 'Playground Portal')
{
    & netsh.exe advfirewall firewall add rule name="Playground Portal" dir=in action=allow protocol=TCP localport=5225 profile=any 2>&1 | Out-Null
    Write-Log 'added firewall rule Playground Portal (TCP 5225)'
}
else { Write-Log 'firewall rule Playground Portal already present' }

# At-logon task, highest privileges, any user, interactive desktop session.
$taskArgs = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + $portalStart + '" -NoBrowser'
$xml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo><Description>Playground Input Portal (pre-approved elevation, runs at logon)</Description></RegistrationInfo>
  <Triggers>
    <LogonTrigger><Enabled>true</Enabled></LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <GroupId>S-1-5-32-545</GroupId>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>true</Hidden>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>powershell.exe</Command>
      <Arguments>$([Security.SecurityElement]::Escape($taskArgs))</Arguments>
      <WorkingDirectory>$root</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@
$xmlPath = Join-Path $env:TEMP ("playground-autostart-" + [guid]::NewGuid().ToString('N') + ".xml")
[IO.File]::WriteAllText($xmlPath, $xml, [Text.Encoding]::Unicode)
try
{
    & schtasks.exe /delete /tn $TaskName /f 2>&1 | Out-Null
    $out = & schtasks.exe /create /tn $TaskName /xml $xmlPath /f 2>&1
    if ($LASTEXITCODE -ne 0)
    {
        Write-Log ("create task failed: " + (($out | Out-String).Trim()))
        exit 1
    }
    Write-Log "installed task '$TaskName' (at logon, highest privileges, any user)"
}
finally
{
    Remove-Item -LiteralPath $xmlPath -Force -ErrorAction SilentlyContinue
}

# Replace a portal that was started without elevation / in the wrong session.
if (-not $NoStart)
{
    try { (New-Object System.Net.WebClient).DownloadString('http://127.0.0.1:5225/api/quit') | Out-Null } catch { }
    Start-Sleep -Milliseconds 1200
    Get-Process -Name Portal -ErrorAction SilentlyContinue | ForEach-Object {
        & taskkill.exe /PID $_.Id /T /F 2>&1 | Out-Null
    }
    Start-Sleep -Milliseconds 500
    $out = & schtasks.exe /run /tn $TaskName 2>&1
    Write-Log ("started portal through task: " + (($out | Out-String).Trim()))
    Start-Sleep -Milliseconds 2500
}

$procs = @(Get-Process -Name Portal -ErrorAction SilentlyContinue)
foreach ($p in $procs) { Write-Log ("portal pid={0} session={1}" -f $p.Id, $p.SessionId) }
if ($procs.Count -eq 0) { Write-Log 'warning: portal did not come up; check logs\portal.log' }
Write-Log 'done'
