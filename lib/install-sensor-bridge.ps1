param(
    [ValidateSet('Install', 'Remove', 'Run')]
    [string]$Mode = 'Install',
    [string]$TaskName = 'PlaygroundSensorBridge',
    [switch]$NoStart
)

# Registers the elevated LibreHardwareMonitor sensor bridge as a hidden,
# highest-privileges scheduled task for the interactive user. The bridge needs
# elevation + PawnIO for CPU package/core temperatures, SuperIO fans/voltages
# and storage SMART temperatures; it writes logs\sensors.json for the portal.
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$logDir = Join-Path $root 'logs'
try { New-Item -ItemType Directory -Force -Path $logDir | Out-Null } catch { }
$logPath = Join-Path $logDir 'sensor-bridge-install.log'
$bridgeDll = Join-Path $root 'lhm\bridge\out\SensorBridge.dll'
$dotnet = Join-Path $root 'tools\dotnet\dotnet.exe'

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

if (-not (Test-Admin))
{
    if ($Mode -eq 'Run')
    {
        $out = & schtasks.exe /run /tn $TaskName 2>&1
        Write-Log ("run task '$TaskName': " + (($out | Out-String).Trim()))
        exit $LASTEXITCODE
    }
    Write-Log "elevation required for $Mode"
    exit 1
}

if ($Mode -eq 'Remove')
{
    $out = & schtasks.exe /delete /tn $TaskName /f 2>&1
    Write-Log ("remove task '$TaskName' exit=$LASTEXITCODE " + (($out | Out-String).Trim()))
    exit 0
}

if ($Mode -eq 'Run')
{
    $out = & schtasks.exe /run /tn $TaskName 2>&1
    Write-Log ("run task '$TaskName' exit=$LASTEXITCODE " + (($out | Out-String).Trim()))
    exit $LASTEXITCODE
}

if (-not (Test-Path -LiteralPath $bridgeDll)) { Write-Log "missing $bridgeDll"; exit 1 }
if (-not (Test-Path -LiteralPath $dotnet)) { Write-Log "missing $dotnet"; exit 1 }

$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$args = '"' + $bridgeDll + '"'
$wd = Split-Path -Parent $bridgeDll
$taskArgs = [Security.SecurityElement]::Escape($args)
$taskWd = [Security.SecurityElement]::Escape($wd)
$xml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo><Description>Playground elevated sensor bridge (LibreHardwareMonitor -> logs\sensors.json)</Description></RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>$sid</UserId>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>$sid</UserId>
      <LogonType>InteractiveToken</LogonType>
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
    <Priority>5</Priority>
    <RestartOnFailure><Interval>PT1M</Interval><Count>999</Count></RestartOnFailure>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>$dotnet</Command>
      <Arguments>$taskArgs</Arguments>
      <WorkingDirectory>$taskWd</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@
$xmlPath = Join-Path $env:TEMP ("playground-sensor-" + [guid]::NewGuid().ToString('N') + ".xml")
[IO.File]::WriteAllText($xmlPath, $xml, [Text.Encoding]::Unicode)
$createOut = & schtasks.exe /create /tn $TaskName /xml $xmlPath /f 2>&1
$createCode = $LASTEXITCODE
Remove-Item -LiteralPath $xmlPath -Force -ErrorAction SilentlyContinue
Write-Log ("create task '$TaskName' exit=$createCode " + (($createOut | Out-String).Trim()))
if ($createCode -ne 0) { exit $createCode }

if (-not $NoStart)
{
    $runOut = & schtasks.exe /run /tn $TaskName 2>&1
    Write-Log ("start task '$TaskName' exit=$LASTEXITCODE " + (($runOut | Out-String).Trim()))
}
exit 0
