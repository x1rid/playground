param(
    [Parameter(Mandatory = $true)][string]$Script,
    [string]$Arguments = '',
    [string]$TaskName = 'PlaygroundSession1'
)

# Launch a PowerShell script in the logged-on console session (session 1),
# elevated, from a session-0 / background context. Requires an elevated shell.
#
#   run-in-session1.ps1 -Script C:\ADMIN\Playground.ps1 -Arguments '-Show rickroll10'
#
# Creates a one-shot interactive scheduled task, runs it, removes it. The task
# action is lib\session1-launch.ps1, which starts the target detached so it
# survives the task being deleted.

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Script)) { throw "script not found: $Script" }
$isAdmin = (New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
cmd /c "net session >nul 2>&1"
if ($LASTEXITCODE -ne 0) { throw 'run-in-session1 needs an elevated shell' }

$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value

$inner = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' +
    (Join-Path $PSScriptRoot 'session1-launch.ps1') + '" -Script "' + $Script + '"'
if ($Arguments) { $inner += ' -Arguments "' + $Arguments + '"' }

$xml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo><Description>Playground session-1 launcher (one-shot)</Description></RegistrationInfo>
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
    <StartWhenAvailable>false</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>true</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT5M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>powershell.exe</Command>
      <Arguments>$([Security.SecurityElement]::Escape($inner))</Arguments>
    </Exec>
  </Actions>
</Task>
"@

$xmlPath = Join-Path $env:TEMP ("playground-task-" + [guid]::NewGuid().ToString('N') + ".xml")
[IO.File]::WriteAllText($xmlPath, $xml, [Text.Encoding]::Unicode)

try {
    cmd /c "schtasks /delete /tn `"$TaskName`" /f >nul 2>&1"
    cmd /c "schtasks /create /tn `"$TaskName`" /xml `"$xmlPath`" /f >nul 2>&1"
    if ($LASTEXITCODE -ne 0) { throw 'schtasks create failed' }
    cmd /c "schtasks /run /tn `"$TaskName`" >nul 2>&1"
    Write-Output ("launched in console session: {0} {1}" -f $Script, $Arguments)
    Start-Sleep -Milliseconds 2500
}
finally {
    cmd /c "schtasks /delete /tn `"$TaskName`" /f >nul 2>&1"
    Remove-Item -LiteralPath $xmlPath -Force -ErrorAction SilentlyContinue
}
