param(
    [switch]$NoBrowser,
    [switch]$Quiet
)

# Swap a freshly built Portal.exe.new into place and restart the portal.
#
# The running portal holds Portal.exe open, so the binary cannot be replaced
# in place. This stops every Portal.exe that lives in this folder (never one
# from another directory), swaps the file, and relaunches through
# lib\portal-launch.ps1 so the normal pre-approved-task / UAC path is reused.

$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'Portal.exe'
$new = Join-Path $root 'Portal.exe.new'

function Write-Step($msg) { if (-not $Quiet) { Write-Host $msg } }

if (-not (Test-Path -LiteralPath $new))
{
    Write-Host "Nothing to do: $new not found." -ForegroundColor Yellow
    Write-Host 'Build first:  powershell -File tools\build-all.ps1'
    exit 1
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin)
{
    Write-Step 'Elevating to swap Portal.exe...'
    $ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $argLine = '-NoProfile -ExecutionPolicy Bypass -File "' + $PSCommandPath + '" -Quiet'
    if ($NoBrowser) { $argLine += ' -NoBrowser' }
    Start-Process -FilePath $ps -ArgumentList $argLine -Verb RunAs
    exit 0
}

$stopped = 0
Get-Process -Name 'Portal' -ErrorAction SilentlyContinue | ForEach-Object {
    $path = ''
    try { $path = $_.Path } catch { }
    if ($path -and ($path -ieq $exe))
    {
        Write-Step ("Stopping Portal.exe pid " + $_.Id)
        try { Stop-Process -Id $_.Id -Force -ErrorAction Stop; $stopped++ } catch { }
    }
}
if ($stopped -gt 0) { Start-Sleep -Milliseconds 700 }

try
{
    Move-Item -LiteralPath $new -Destination $exe -Force -ErrorAction Stop
    Write-Step 'Portal.exe updated.'
}
catch
{
    Write-Host ('Swap failed: ' + $_.Exception.Message) -ForegroundColor Red
    Write-Host 'The portal is probably still running. Close it, then run this again.'
    exit 1
}

# Restart through the normal launcher (pre-approved task, else one UAC prompt).
$launch = Join-Path $PSScriptRoot 'portal-launch.ps1'
if (Test-Path -LiteralPath $launch)
{
    $args2 = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $launch)
    if ($NoBrowser) { $args2 += '-NoBrowser' }
    Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') -ArgumentList $args2
}

Write-Step 'Token (LAN access) is in logs\portal-token.txt.'
